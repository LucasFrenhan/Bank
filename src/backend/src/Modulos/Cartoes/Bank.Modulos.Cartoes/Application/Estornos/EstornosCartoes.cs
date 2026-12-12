using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Application.Estornos;

/// <summary>Conversões do estorno de Cartões para o contrato público.</summary>
internal static class ContratoEstorno
{
    public static EstornoDaCobranca Para(Estorno estorno)
    {
        ArgumentNullException.ThrowIfNull(estorno);
        return new EstornoDaCobranca(
            EstornoRef.De(estorno.Id.Valor), estorno.CobrancaId, Estado(estorno.Estado), Origem(estorno.Origem), estorno.Motivo, estorno.SolicitadoEm, estorno.DecididoEm);
    }

    public static EstadoEstorno Estado(SituacaoEstorno situacao) => situacao switch
    {
        SituacaoEstorno.AguardandoBandeira => EstadoEstorno.AguardandoBandeira,
        SituacaoEstorno.Aprovado => EstadoEstorno.Aprovado,
        SituacaoEstorno.Recusado => EstadoEstorno.Recusado,
        SituacaoEstorno.Expirado => EstadoEstorno.Expirado,
        _ => throw new ArgumentOutOfRangeException(nameof(situacao), situacao, "Situação de estorno desconhecida."),
    };

    public static OrigemEstorno Origem(OrigemDoEstorno origem) => origem switch
    {
        OrigemDoEstorno.Cobrador => OrigemEstorno.Cobrador,
        OrigemDoEstorno.Bandeira => OrigemEstorno.Bandeira,
        _ => throw new ArgumentOutOfRangeException(nameof(origem), origem, "Origem de estorno desconhecida."),
    };

    /// <summary>Tag <c>origem</c> da métrica.</summary>
    public static string Tag(OrigemDoEstorno origem) => origem == OrigemDoEstorno.Cobrador ? "cobrador" : "bandeira";
}

/// <summary>
/// Pedido e consulta do estorno pelo cobrador (specs/027-pagamento-parcial-estorno, FR-009 a FR-014; research R5, R7;
/// contracts/contratos-publicos.md): prazo de <c>Cartoes:PrazoEstornoDias</c> dias corridos desde a compra (o último
/// incluso), um estorno ativo por compra, idempotência pela chave e o evento <c>cartoes.estorno-solicitado</c>, que o
/// Worker envia à bandeira.
/// </summary>
internal sealed partial class EstornosCartoes(
    ICartaoRepositorio cartoes,
    IEstornoRepositorio estornos,
    ISaidaDeEventos saida,
    IOptionsMonitor<CartoesOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasCartoes metricas,
    ILogger<EstornosCartoes> logger) : IEstornosCartoes
{
    public async Task<Resultado<EstornoSolicitado>> SolicitarAsync(ReferenciaCobranca cobranca, Guid chaveIdempotencia, CancellationToken cancellationToken)
    {
        if (!cartoes.EmTransacao)
        {
            throw new InvalidOperationException("O pedido de estorno exige a unidade de trabalho de quem chama.");
        }

        if (chaveIdempotencia == Guid.Empty)
        {
            throw new ArgumentException("A chave de idempotência é obrigatória.", nameof(chaveIdempotencia));
        }

        var estornavel = await estornos.ObterCompraDaCobrancaAsync(cobranca, cancellationToken);
        if (estornavel is not { AutorizacaoBandeiraId: { } autorizacao })
        {
            return Resultado.Falha<EstornoSolicitado>(ErrosCartoes.CobrancaNaoEstornavel);
        }

        var compra = estornavel.Compra;
        _ = await cartoes.BloquearAsync(compra.CartaoId, cancellationToken)
            ?? throw new InvalidOperationException("O cartão da compra não foi encontrado para bloqueio.");

        if (await estornos.ObterPorChaveAsync(compra.Id, chaveIdempotencia, cancellationToken) is { } repetido)
        {
            return Resultado.Ok(new EstornoSolicitado(ContratoEstorno.Para(repetido), Repetido: true));
        }

        var agora = relogio.AgoraEmMicrossegundos();
        var indisponivel = await IndisponibilidadeAsync(compra, agora, cancellationToken);
        if (indisponivel is not null)
        {
            return Resultado.Falha<EstornoSolicitado>(indisponivel);
        }

        var estorno = Estorno.PeloCobrador(compra, chaveIdempotencia, agora);
        estornos.Adicionar(estorno);
        saida.Adicionar(EstornoSolicitadoV1.Criar(estorno, autorizacao, agora));
        metricas.RegistrarEstorno(ContratoEstorno.Tag(estorno.Origem), "solicitado");
        LogSolicitado(logger, estorno.Id.Valor, compra.Id.Valor, estorno.Valor);
        return Resultado.Ok(new EstornoSolicitado(ContratoEstorno.Para(estorno), Repetido: false));
    }

    public async Task<IReadOnlyDictionary<ReferenciaCobranca, EstornoDaCobranca>> ObterAsync(
        IReadOnlyCollection<ReferenciaCobranca> cobrancas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cobrancas);
        if (cobrancas.Count == 0)
        {
            return new Dictionary<ReferenciaCobranca, EstornoDaCobranca>();
        }

        var recentes = await estornos.ListarMaisRecentesAsync(cobrancas, cancellationToken);
        return recentes.ToDictionary(e => e.CobrancaId, ContratoEstorno.Para);
    }

    public async Task<Erro?> VerificarAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken)
    {
        var estornavel = await estornos.ObterCompraDaCobrancaAsync(cobranca, cancellationToken);
        return estornavel is not { AutorizacaoBandeiraId: not null }
            ? ErrosCartoes.CobrancaNaoEstornavel
            : await IndisponibilidadeAsync(estornavel.Compra, relogio.GetUtcNow(), cancellationToken);
    }

    /// <summary>Estorno ativo (FR-014) ou prazo encerrado (FR-009): o 30º dia corrido depois da compra ainda vale.</summary>
    private async Task<Erro?> IndisponibilidadeAsync(CompraCartao compra, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        if (await estornos.ObterAtivoAsync(compra.Id, cancellationToken) is not null)
        {
            return ErrosCartoes.EstornoJaExistente;
        }

        var diaDaCompra = calendario.Hoje(compra.AutorizadaEm).Data;
        var hoje = calendario.Hoje(agora).Data;
        return hoje.DayNumber - diaDaCompra.DayNumber > opcoes.CurrentValue.PrazoEstornoDias ? ErrosCartoes.PrazoEstornoEncerrado : null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Estorno {EstornoId} da compra {CompraId} solicitado pelo cobrador: valor {Valor}")]
    private static partial void LogSolicitado(ILogger logger, Guid estornoId, Guid compraId, decimal valor);
}
