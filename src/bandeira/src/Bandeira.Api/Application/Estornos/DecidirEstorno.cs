using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Application.Observabilidade;
using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;

namespace Bandeira.Api.Application.Estornos;

/// <summary>Corpo de <c>POST /operacao/v1/estornos/{id}/recusa</c>.</summary>
internal sealed record PedidoRecusaEstorno(string? Motivo);

/// <summary>
/// Decisão de um estorno pendente pelo operador ou pela rotina (specs/027-pagamento-parcial-estorno, FR-012a; research R7):
/// aprovar ou recusar, com o aviso para o emissor na mesma transação. A decisão não muda (<c>estorno-ja-decidido</c>);
/// repetir a mesma devolve o estorno sem novo aviso.
/// </summary>
internal sealed class DecidirEstorno(
    ICartaoBandeiraRepositorio cartoes,
    IEstornoRepositorio estornos,
    IUnidadeDeTrabalho unidade,
    MetricasBandeira metricas,
    TimeProvider relogio)
{
    public Task<Resultado<EstornoBandeira>> AprovarAsync(EstornoBandeiraId id, CancellationToken cancellationToken) =>
        unidade.EmTransacaoAsync(ct => DecidirAsync(id, (e, agora) => e.Aprovar(agora), ct), cancellationToken);

    public Task<Resultado<EstornoBandeira>> RecusarAsync(EstornoBandeiraId id, PedidoRecusaEstorno pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var validacao = new Validacao();
        validacao.Exigir(!string.IsNullOrWhiteSpace(pedido.Motivo), "motivo", "Informe o motivo.");
        validacao.Exigir(pedido.Motivo is null || pedido.Motivo.Length <= EstornoBandeira.TamanhoMaximoMotivo, "motivo",
            $"Use no máximo {EstornoBandeira.TamanhoMaximoMotivo} caracteres.");
        if (!validacao.Valida)
        {
            return Task.FromResult<Resultado<EstornoBandeira>>(validacao.ParaErro());
        }

        var motivo = pedido.Motivo!.Trim();
        return unidade.EmTransacaoAsync(ct => DecidirAsync(id, (e, agora) => e.Recusar(motivo, agora), ct), cancellationToken);
    }

    /// <summary>Aprovação automática (research R7): os pendentes criados antes do prazo, em lote, um por transação.</summary>
    public async Task<int> AprovarPendentesAsync(TimeSpan aprovacaoAutomaticaApos, int lote, CancellationToken cancellationToken)
    {
        var pendentes = await estornos.ListarPendentesAsync(relogio.GetUtcNow() - aprovacaoAutomaticaApos, lote, cancellationToken);
        var aprovados = 0;
        foreach (var id in pendentes)
        {
            var resultado = await AprovarAsync(id, cancellationToken);
            if (resultado.Valor is { Situacao: SituacaoEstornoBandeira.Aprovado })
            {
                aprovados++;
            }
        }

        return aprovados;
    }

    private async Task<Resultado<EstornoBandeira>> DecidirAsync(
        EstornoBandeiraId id, Func<EstornoBandeira, DateTimeOffset, EfeitoDecisaoEstorno> decisao, CancellationToken cancellationToken)
    {
        var lido = await estornos.ObterAsync(id, cancellationToken);
        if (lido is null)
        {
            return ErrosBandeira.EstornoNaoEncontrado;
        }

        _ = await cartoes.BloquearAsync(lido.CartaoId, cancellationToken);
        var estorno = await estornos.ObterParaAlterarAsync(id, cancellationToken)
            ?? throw new InvalidOperationException($"Estorno {id} sumiu.");
        var agora = relogio.GetUtcNow();
        switch (decisao(estorno, agora))
        {
            case EfeitoDecisaoEstorno.JaDecidido:
                return ErrosBandeira.EstornoJaDecidido;
            case EfeitoDecisaoEstorno.Decidido:
                estornos.Adicionar(AvisoEstorno.Para(estorno, agora));
                metricas.Estorno(CodigosEstorno.Origem(estorno.Origem), CodigosEstorno.Situacao(estorno.Situacao));
                break;
        }

        return estorno;
    }
}

/// <summary>
/// Estorno iniciado pelo operador (specs/027-pagamento-parcial-estorno, US3, FR-019): nasce aprovado, com aviso. Se a
/// autorização já tiver um pendente do emissor, aprova esse; um aprovado é devolvido sem mudança.
/// </summary>
internal sealed class IniciarEstornoOperador(
    ICartaoBandeiraRepositorio cartoes,
    IAutorizacaoBandeiraRepositorio autorizacoes,
    IEstornoRepositorio estornos,
    IUnidadeDeTrabalho unidade,
    MetricasBandeira metricas,
    TimeProvider relogio)
{
    public async Task<Resultado<EstornoBandeira>> ExecutarAsync(AutorizacaoBandeiraId autorizacaoId, CancellationToken cancellationToken)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                return await unidade.EmTransacaoAsync(ct => IniciarAsync(autorizacaoId, ct), cancellationToken);
            }
            catch (ViolacaoUnicidadeException) when (tentativa == 1)
            {
                // Um pedido do emissor gravou no meio: a segunda volta aprova esse.
            }
        }
    }

    private async Task<Resultado<EstornoBandeira>> IniciarAsync(AutorizacaoBandeiraId autorizacaoId, CancellationToken cancellationToken)
    {
        var autorizacao = await autorizacoes.ObterAsync(autorizacaoId, emissor: null, cancellationToken);
        if (autorizacao is null)
        {
            return ErrosBandeira.AutorizacaoNaoEncontrada;
        }

        if (!EstornoBandeira.Estornavel(autorizacao))
        {
            return ErrosBandeira.AutorizacaoNaoConfirmada;
        }

        _ = await cartoes.BloquearAsync(autorizacao.CartaoId!.Value, cancellationToken);
        var agora = relogio.GetUtcNow();
        var estorno = await estornos.ObterAtivoAsync(autorizacaoId, cancellationToken);
        if (estorno is null)
        {
            estorno = EstornoBandeira.PeloOperador(EstornoBandeiraId.Novo(agora), autorizacao, agora);
            estornos.Adicionar(estorno);
        }
        else if (estorno.Aprovar(agora) != EfeitoDecisaoEstorno.Decidido)
        {
            return estorno;
        }

        estornos.Adicionar(AvisoEstorno.Para(estorno, agora));
        metricas.Estorno(CodigosEstorno.Origem(OrigemEstornoBandeira.Operador), CodigosEstorno.Situacao(estorno.Situacao));
        return estorno;
    }
}

/// <summary>Lista do operador, do mais antigo para o mais novo.</summary>
internal sealed class ListarEstornos(IEstornoRepositorio estornos)
{
    public const int Limite = 200;

    public Task<IReadOnlyList<EstornoBandeira>> ExecutarAsync(SituacaoEstornoBandeira? situacao, CancellationToken cancellationToken) =>
        estornos.ListarAsync(situacao, Limite, cancellationToken);
}
