using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Application.Observabilidade;
using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;

namespace Bandeira.Api.Application.Avisos;

/// <summary>Corpo de <c>POST /v1/cartoes/{cartaoId}/pagamentos-fatura</c>.</summary>
internal sealed record PedidoPagamentoFatura(Guid? FaturaId, decimal? Valor, string? Moeda);

internal sealed record PagamentoFaturaRegistrado(FaturaEmissorId FaturaId, CartaoBandeira Cartao, bool Repetido);

/// <summary>Efeito do aviso de inadimplência (contracts/bandeira-api.md).</summary>
internal enum EfeitoInadimplencia
{
    Marcada,
    Repetida,
    IgnoradaFaturaPaga,
}

internal sealed record InadimplenciaRegistrada(FaturaEmissorId FaturaId, CartaoBandeira Cartao, EfeitoInadimplencia Efeito);

/// <summary>
/// Pagamento de fatura (FR-008, FR-024): libera o valor (zero, se só quitou juros: specs/027-pagamento-parcial-estorno,
/// FR-007) e tira a fatura da inadimplência, uma vez por
/// (cartão, fatura). Valor acima do utilizado → <c>liberacao-acima-do-utilizado</c>, sem gravar nada.
/// </summary>
internal sealed class RegistrarPagamentoFatura(
    ICartaoBandeiraRepositorio cartoes,
    IAvisosRepositorio avisos,
    IUnidadeDeTrabalho unidade,
    MetricasBandeira metricas,
    TimeProvider relogio)
{
    public const string Tipo = "pagamento-fatura";

    public async Task<Resultado<PagamentoFaturaRegistrado>> ExecutarAsync(
        string emissor, CartaoBandeiraId cartaoId, PedidoPagamentoFatura pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var validacao = new Validacao();
        validacao.Exigir(pedido.FaturaId is { } f && f != Guid.Empty, "faturaId", "Informe o id da fatura.");
        validacao.ExigirValorNaoNegativo(pedido.Valor, "valor"); // 0: só quitou juros (specs/027-pagamento-parcial-estorno, FR-007)
        validacao.ExigirMoeda(pedido.Moeda);
        if (!validacao.Valida)
        {
            return validacao.ParaErro();
        }

        var faturaId = FaturaEmissorId.De(pedido.FaturaId!.Value);
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                var resultado = await unidade.EmTransacaoAsync(ct => AplicarAsync(emissor, cartaoId, faturaId, pedido.Valor!.Value, ct), cancellationToken);
                if (resultado.Valor is { } registrado)
                {
                    metricas.Aviso(Tipo, registrado.Repetido);
                }

                return resultado;
            }
            catch (ViolacaoUnicidadeException) when (tentativa == 1)
            {
                // Aviso repetido em paralelo: a segunda volta o vê como repetido.
            }
        }
    }

    private async Task<Resultado<PagamentoFaturaRegistrado>> AplicarAsync(
        string emissor, CartaoBandeiraId cartaoId, FaturaEmissorId faturaId, decimal valor, CancellationToken cancellationToken)
    {
        var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken);
        if (cartao is null || !string.Equals(cartao.Emissor, emissor, StringComparison.Ordinal))
        {
            return ErrosBandeira.CartaoNaoEncontrado;
        }

        if (await avisos.ObterPagamentoAsync(cartaoId, faturaId, cancellationToken) is not null)
        {
            return new PagamentoFaturaRegistrado(faturaId, cartao, Repetido: true);
        }

        if (valor > cartao.LimiteUtilizado)
        {
            return ErrosBandeira.LiberacaoAcimaDoUtilizado;
        }

        if (valor > 0)
        {
            cartao.Liberar(valor);
        }

        cartao.RemoverInadimplencia(faturaId);
        avisos.Adicionar(new PagamentoFatura(cartaoId, faturaId, valor, relogio.GetUtcNow()));
        return new PagamentoFaturaRegistrado(faturaId, cartao, Repetido: false);
    }
}

/// <summary>
/// Inadimplência (FR-009, FR-025): marca a fatura em atraso, uma vez por (cartão, fatura). Fatura já
/// paga é ignorada, porque o pagamento pode chegar antes do aviso de vencimento (filas diferentes).
/// </summary>
internal sealed class RegistrarInadimplencia(
    ICartaoBandeiraRepositorio cartoes,
    IAvisosRepositorio avisos,
    IUnidadeDeTrabalho unidade,
    MetricasBandeira metricas,
    TimeProvider relogio)
{
    public const string Tipo = "inadimplencia";

    public async Task<Resultado<InadimplenciaRegistrada>> ExecutarAsync(
        string emissor, CartaoBandeiraId cartaoId, Guid? faturaId, CancellationToken cancellationToken)
    {
        if (faturaId is not { } id || id == Guid.Empty)
        {
            var validacao = new Validacao();
            validacao.Exigir(false, "faturaId", "Informe o id da fatura.");
            return validacao.ParaErro();
        }

        var fatura = FaturaEmissorId.De(id);
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                var resultado = await unidade.EmTransacaoAsync(ct => AplicarAsync(emissor, cartaoId, fatura, ct), cancellationToken);
                if (resultado.Valor is { } registrada)
                {
                    metricas.Aviso(Tipo, registrada.Efeito != EfeitoInadimplencia.Marcada);
                }

                return resultado;
            }
            catch (ViolacaoUnicidadeException) when (tentativa == 1)
            {
                // Aviso repetido em paralelo: a segunda volta o vê como repetido.
            }
        }
    }

    private async Task<Resultado<InadimplenciaRegistrada>> AplicarAsync(
        string emissor, CartaoBandeiraId cartaoId, FaturaEmissorId faturaId, CancellationToken cancellationToken)
    {
        var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken);
        if (cartao is null || !string.Equals(cartao.Emissor, emissor, StringComparison.Ordinal))
        {
            return ErrosBandeira.CartaoNaoEncontrado;
        }

        if (await avisos.ObterPagamentoAsync(cartaoId, faturaId, cancellationToken) is not null)
        {
            return new InadimplenciaRegistrada(faturaId, cartao, EfeitoInadimplencia.IgnoradaFaturaPaga);
        }

        var efeito = cartao.MarcarInadimplencia(faturaId, relogio.GetUtcNow()) ? EfeitoInadimplencia.Marcada : EfeitoInadimplencia.Repetida;
        return new InadimplenciaRegistrada(faturaId, cartao, efeito);
    }
}
