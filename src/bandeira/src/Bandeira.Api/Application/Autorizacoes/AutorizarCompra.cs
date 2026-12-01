using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Application.Idempotencia;
using Bandeira.Api.Application.Observabilidade;
using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;
using Microsoft.Extensions.Logging;

namespace Bandeira.Api.Application.Autorizacoes;

/// <summary>Corpo de <c>POST /v1/autorizacoes</c>. O <see cref="ToString"/> não mostra o número.</summary>
internal sealed record PedidoAutorizacao(
    string? Numero,
    string? Validade,
    decimal? Valor,
    string? Moeda,
    string? Estabelecimento,
    int? Parcelas)
{
    public override string ToString() =>
        $"PedidoAutorizacao {{ Numero = ****{(Numero is { Length: >= 4 } n ? n[^4..] : string.Empty)}, Valor = {Valor}, Parcelas = {Parcelas} }}";
}

/// <summary>A autorização e o cartão dela (nulo em <c>cartao-nao-registrado</c>).</summary>
internal sealed record AutorizacaoDecidida(AutorizacaoBandeira Autorizacao, CartaoBandeira? Cartao);

/// <summary>
/// Autoriza uma compra (FR-004 a FR-006, FR-023): acha o cartão pela impressão do número e pelo
/// emissor, bloqueia-o (<c>FOR UPDATE</c>), aplica a idempotência por (emissor, chave) e grava a
/// decisão. A aprovação reserva o valor.
/// </summary>
internal sealed partial class AutorizarCompra(
    ICartaoBandeiraRepositorio cartoes,
    IAutorizacaoBandeiraRepositorio autorizacoes,
    IUnidadeDeTrabalho unidade,
    IImpressaoNumero impressao,
    MetricasBandeira metricas,
    TimeProvider relogio,
    ILogger<AutorizarCompra> logger)
{
    public async Task<Resultado<AutorizacaoDecidida>> ExecutarAsync(string emissor, Guid chave, PedidoAutorizacao pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (Validar(pedido) is { } invalido)
        {
            return invalido;
        }

        var impressaoNumero = impressao.Calcular(pedido.Numero!);
        var estabelecimento = pedido.Estabelecimento!.Trim();
        var hash = HashRequisicao.Calcular(impressaoNumero, pedido.Validade, pedido.Valor, pedido.Moeda, estabelecimento, pedido.Parcelas);

        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                var (resultado, nova) = await unidade.EmTransacaoAsync(
                    ct => DecidirAsync(emissor, chave, hash, impressaoNumero, pedido, estabelecimento, ct),
                    cancellationToken);
                if (nova && resultado.Valor is { } decidida)
                {
                    Registrar(decidida);
                }

                return resultado;
            }
            catch (ViolacaoUnicidadeException) when (tentativa == 1)
            {
                // A mesma chave foi gravada por outra requisição agora: a segunda volta devolve a decisão dela.
            }
        }
    }

    private async Task<(Resultado<AutorizacaoDecidida> Resultado, bool Nova)> DecidirAsync(
        string emissor, Guid chave, string hash, string impressaoNumero, PedidoAutorizacao pedido, string estabelecimento,
        CancellationToken cancellationToken)
    {
        var cartaoId = await cartoes.ObterIdPorImpressaoAsync(impressaoNumero, emissor, cancellationToken);
        var cartao = cartaoId is { } id ? await cartoes.BloquearAsync(id, cancellationToken) : null;

        // Depois do bloqueio: uma requisição paralela com a mesma chave já terá confirmado a dela.
        if (await autorizacoes.ObterPorChaveAsync(emissor, chave, cancellationToken) is { } existente)
        {
            return existente.HashRequisicao == hash
                ? (new AutorizacaoDecidida(existente, existente.CartaoId is null ? null : cartao), false)
                : (ErrosBandeira.IdempotenciaDivergente, false);
        }

        var agora = relogio.GetUtcNow();
        var autorizacaoId = AutorizacaoBandeiraId.Novo(agora);
        var valor = pedido.Valor!.Value;
        var parcelas = (short)pedido.Parcelas!.Value;

        AutorizacaoBandeira autorizacao;
        if (cartao is null || !string.Equals(cartao.Validade, pedido.Validade, StringComparison.Ordinal))
        {
            autorizacao = AutorizacaoBandeira.Recusar(
                autorizacaoId, null, emissor, chave, hash, valor, estabelecimento, parcelas, MotivoRecusaBandeira.CartaoNaoRegistrado, agora);
            cartao = null;
        }
        else if (cartao.Decidir(valor) is { } motivo)
        {
            autorizacao = AutorizacaoBandeira.Recusar(autorizacaoId, cartao.Id, emissor, chave, hash, valor, estabelecimento, parcelas, motivo, agora);
        }
        else
        {
            autorizacao = AutorizacaoBandeira.Aprovar(autorizacaoId, cartao, emissor, chave, hash, valor, estabelecimento, parcelas, agora);
        }

        autorizacoes.Adicionar(autorizacao);
        return (new AutorizacaoDecidida(autorizacao, cartao), true);
    }

    private void Registrar(AutorizacaoDecidida decidida)
    {
        var autorizacao = decidida.Autorizacao;
        var resultado = autorizacao.Resultado == ResultadoAutorizacao.Aprovada ? "aprovada" : "recusada";
        metricas.Autorizacao(resultado, autorizacao.Motivo);
        if (logger.IsEnabled(LogLevel.Information))
        {
            var cartaoId = autorizacao.CartaoId is { } id ? id.Valor.ToString() : "-";
            LogDecidida(logger, autorizacao.Id, resultado, autorizacao.Motivo ?? "-", cartaoId, decidida.Cartao?.UltimosDigitos ?? "-");
        }
    }

    private static Erro? Validar(PedidoAutorizacao pedido)
    {
        var validacao = new Validacao();
        validacao.Exigir(Validacao.NumeroValido(pedido.Numero), "numero", "Informe os 16 dígitos do número.");
        validacao.Exigir(Validacao.ValidadeValida(pedido.Validade), "validade", "Use MM/AA.");
        validacao.ExigirValor(pedido.Valor, "valor");
        validacao.ExigirMoeda(pedido.Moeda);
        validacao.Exigir(
            !string.IsNullOrWhiteSpace(pedido.Estabelecimento) && pedido.Estabelecimento.Trim().Length <= AutorizacaoBandeira.TamanhoMaximoEstabelecimento,
            "estabelecimento",
            $"Informe o estabelecimento, com até {AutorizacaoBandeira.TamanhoMaximoEstabelecimento} caracteres.");
        validacao.Exigir(pedido.Parcelas is >= 1 and <= short.MaxValue, "parcelas", "Pelo menos uma parcela.");
        return validacao.Valida ? null : validacao.ParaErro();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Autorização {AutorizacaoId} {Resultado} ({Motivo}), cartão {CartaoId}, final {UltimosDigitos}")]
    private static partial void LogDecidida(ILogger logger, AutorizacaoBandeiraId autorizacaoId, string resultado, string motivo, string cartaoId, string ultimosDigitos);
}
