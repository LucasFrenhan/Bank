using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Application.Observabilidade;
using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;

namespace Bandeira.Api.Application.Estornos;

/// <summary>Códigos do contrato para os enums de estorno (contracts/bandeira-api.md).</summary>
internal static class CodigosEstorno
{
    public static string Origem(OrigemEstornoBandeira origem) => origem == OrigemEstornoBandeira.Emissor ? "emissor" : "operador";

    public static string Situacao(SituacaoEstornoBandeira situacao) => situacao switch
    {
        SituacaoEstornoBandeira.Pendente => "pendente",
        SituacaoEstornoBandeira.Aprovado => "aprovado",
        _ => "recusado",
    };

    public static SituacaoEstornoBandeira? SituacaoDe(string? codigo) => codigo switch
    {
        "pendente" => SituacaoEstornoBandeira.Pendente,
        "aprovado" => SituacaoEstornoBandeira.Aprovado,
        "recusado" => SituacaoEstornoBandeira.Recusado,
        _ => null,
    };
}

/// <summary>
/// Pedido de estorno do emissor (specs/027-pagamento-parcial-estorno, FR-012a; research R7): fica pendente. A mesma chave
/// devolve o mesmo estorno, e um pendente ou aprovado da autorização é devolvido no lugar de um novo. Só compra
/// confirmada: senão <c>autorizacao-nao-confirmada</c>, e o emissor tenta de novo.
/// </summary>
internal sealed class SolicitarEstorno(
    ICartaoBandeiraRepositorio cartoes,
    IAutorizacaoBandeiraRepositorio autorizacoes,
    IEstornoRepositorio estornos,
    IUnidadeDeTrabalho unidade,
    MetricasBandeira metricas,
    TimeProvider relogio)
{
    public async Task<Resultado<EstornoBandeira>> ExecutarAsync(
        string emissor, AutorizacaoBandeiraId autorizacaoId, Guid chave, CancellationToken cancellationToken)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                return await unidade.EmTransacaoAsync(ct => SolicitarAsync(emissor, autorizacaoId, chave, ct), cancellationToken);
            }
            catch (ViolacaoUnicidadeException) when (tentativa == 1)
            {
                // Outro pedido da mesma autorização gravou no meio: a segunda volta devolve esse.
            }
        }
    }

    private async Task<Resultado<EstornoBandeira>> SolicitarAsync(
        string emissor, AutorizacaoBandeiraId autorizacaoId, Guid chave, CancellationToken cancellationToken)
    {
        var autorizacao = await autorizacoes.ObterAsync(autorizacaoId, emissor, cancellationToken);
        if (autorizacao is null)
        {
            return ErrosBandeira.AutorizacaoNaoEncontrada;
        }

        if (await estornos.ObterPorChaveAsync(emissor, chave, cancellationToken) is { } repetido && repetido.AutorizacaoId == autorizacaoId)
        {
            return repetido;
        }

        if (!EstornoBandeira.Estornavel(autorizacao))
        {
            return ErrosBandeira.AutorizacaoNaoConfirmada;
        }

        _ = await cartoes.BloquearAsync(autorizacao.CartaoId!.Value, cancellationToken);
        if (await estornos.ObterAtivoAsync(autorizacaoId, cancellationToken) is { } ativo)
        {
            return ativo;
        }

        var estorno = EstornoBandeira.PeloEmissor(EstornoBandeiraId.Novo(relogio.GetUtcNow()), autorizacao, chave, relogio.GetUtcNow());
        estornos.Adicionar(estorno);
        metricas.Estorno(CodigosEstorno.Origem(estorno.Origem), CodigosEstorno.Situacao(estorno.Situacao));
        return estorno;
    }
}
