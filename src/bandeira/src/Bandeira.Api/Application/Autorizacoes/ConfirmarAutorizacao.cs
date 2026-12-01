using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Application.Observabilidade;
using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;

namespace Bandeira.Api.Application.Autorizacoes;

internal sealed record AutorizacaoConfirmada(AutorizacaoBandeira Autorizacao, CartaoBandeira Cartao, bool Tardia);

/// <summary>
/// Confirma a reserva (FR-007, FR-020), idempotente pelo id. Depois de desfeita pela expiração, a
/// confirmação consome de novo, mesmo com o disponível negativo (R4).
/// </summary>
internal sealed class ConfirmarAutorizacao(
    ICartaoBandeiraRepositorio cartoes,
    IAutorizacaoBandeiraRepositorio autorizacoes,
    IUnidadeDeTrabalho unidade,
    MetricasBandeira metricas,
    TimeProvider relogio)
{
    public async Task<Resultado<AutorizacaoConfirmada>> ExecutarAsync(string emissor, AutorizacaoBandeiraId id, CancellationToken cancellationToken)
    {
        var resultado = await unidade.EmTransacaoAsync(ct => ConfirmarAsync(emissor, id, ct), cancellationToken);
        if (resultado.Valor is { Tardia: true })
        {
            metricas.ConfirmacaoTardia();
        }

        return resultado;
    }

    private async Task<Resultado<AutorizacaoConfirmada>> ConfirmarAsync(string emissor, AutorizacaoBandeiraId id, CancellationToken cancellationToken)
    {
        var lida = await autorizacoes.ObterAsync(id, emissor, cancellationToken);
        if (lida is null)
        {
            return ErrosBandeira.AutorizacaoNaoEncontrada;
        }

        if (lida.Resultado != ResultadoAutorizacao.Aprovada || lida.CartaoId is not { } cartaoId)
        {
            return ErrosBandeira.AutorizacaoRecusada;
        }

        // O cartão primeiro: a expiração segue a mesma ordem, então as duas não se cruzam.
        var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken)
            ?? throw new InvalidOperationException($"Cartão {cartaoId} da autorização {id} não existe.");
        var autorizacao = await autorizacoes.ObterParaAlterarAsync(id, cancellationToken)
            ?? throw new InvalidOperationException($"Autorização {id} sumiu.");

        var efeito = autorizacao.Confirmar(cartao, relogio.GetUtcNow());
        return new AutorizacaoConfirmada(autorizacao, cartao, efeito == EfeitoConfirmacao.Tardia);
    }
}

/// <summary>
/// Desfaz as reservas vencidas (FR-007, SC-006), em lotes, uma por transação e cada uma com o cartão
/// bloqueado. Confirmada ou já desfeita não muda.
/// </summary>
internal sealed class ExpirarReservas(
    ICartaoBandeiraRepositorio cartoes,
    IAutorizacaoBandeiraRepositorio autorizacoes,
    IUnidadeDeTrabalho unidade,
    MetricasBandeira metricas,
    TimeProvider relogio)
{
    /// <summary>Quantas reservas foram desfeitas.</summary>
    public async Task<int> ExecutarAsync(int lote, CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        var vencidas = await autorizacoes.ListarReservasVencidasAsync(agora, lote, cancellationToken);
        var desfeitas = 0;
        foreach (var id in vencidas)
        {
            if (await unidade.EmTransacaoAsync(ct => DesfazerAsync(id, agora, ct), cancellationToken))
            {
                metricas.ReservaExpirada();
                desfeitas++;
            }
        }

        return desfeitas;
    }

    private async Task<bool> DesfazerAsync(AutorizacaoBandeiraId id, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var lida = await autorizacoes.ObterAsync(id, emissor: null, cancellationToken);
        if (lida?.CartaoId is not { } cartaoId)
        {
            return false;
        }

        var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken);
        if (cartao is null)
        {
            return false;
        }

        // Relida depois do bloqueio: uma confirmação pode ter chegado no meio.
        var autorizacao = await autorizacoes.ObterParaAlterarAsync(id, cancellationToken);
        return autorizacao is { ReservadaAte: { } prazo } && prazo < agora && autorizacao.Desfazer(cartao);
    }
}
