using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;

namespace Bandeira.Api.Application.Cartoes;

/// <summary>Corpo de <c>POST /v1/cartoes/{cartaoId}/liberacoes</c>.</summary>
internal sealed record PedidoLiberacao(Guid? LiberacaoId, decimal? Valor, string? Moeda);

internal sealed record LiberacaoRegistrada(LiberacaoEmissorId LiberacaoId, CartaoBandeira Cartao, bool Repetida);

/// <summary>
/// Liberação de limite pedida pelo emissor depois de um estorno ou de uma apuração de créditos (specs/027-pagamento-parcial-estorno,
/// research R4): uma vez por (cartão, <c>liberacaoId</c>). Acima do utilizado → <c>liberacao-acima-do-utilizado</c>, sem
/// gravar nada.
/// </summary>
internal sealed class LiberarLimite(
    ICartaoBandeiraRepositorio cartoes,
    IAvisosRepositorio avisos,
    IUnidadeDeTrabalho unidade,
    TimeProvider relogio)
{
    public async Task<Resultado<LiberacaoRegistrada>> ExecutarAsync(
        string emissor, CartaoBandeiraId cartaoId, PedidoLiberacao pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var validacao = new Validacao();
        validacao.Exigir(pedido.LiberacaoId is { } l && l != Guid.Empty, "liberacaoId", "Informe o id da liberação.");
        validacao.ExigirValor(pedido.Valor, "valor");
        validacao.ExigirMoeda(pedido.Moeda);
        if (!validacao.Valida)
        {
            return validacao.ParaErro();
        }

        var liberacaoId = LiberacaoEmissorId.De(pedido.LiberacaoId!.Value);
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                return await unidade.EmTransacaoAsync(ct => AplicarAsync(emissor, cartaoId, liberacaoId, pedido.Valor!.Value, ct), cancellationToken);
            }
            catch (ViolacaoUnicidadeException) when (tentativa == 1)
            {
                // Repetida em paralelo: a segunda volta a vê como repetida.
            }
        }
    }

    private async Task<Resultado<LiberacaoRegistrada>> AplicarAsync(
        string emissor, CartaoBandeiraId cartaoId, LiberacaoEmissorId liberacaoId, decimal valor, CancellationToken cancellationToken)
    {
        var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken);
        if (cartao is null || !string.Equals(cartao.Emissor, emissor, StringComparison.Ordinal))
        {
            return ErrosBandeira.CartaoNaoEncontrado;
        }

        if (await avisos.ObterLiberacaoAsync(cartaoId, liberacaoId, cancellationToken) is not null)
        {
            return new LiberacaoRegistrada(liberacaoId, cartao, Repetida: true);
        }

        if (valor > cartao.LimiteUtilizado)
        {
            return ErrosBandeira.LiberacaoAcimaDoUtilizado;
        }

        cartao.Liberar(valor);
        avisos.Adicionar(new LiberacaoLimite(cartaoId, liberacaoId, valor, relogio.GetUtcNow()));
        return new LiberacaoRegistrada(liberacaoId, cartao, Repetida: false);
    }
}
