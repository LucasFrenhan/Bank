using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Estornos;

/// <summary>
/// Efeito da decisão do estorno no cobrador, na transação de Cartões (specs/027-pagamento-parcial-estorno, research R5,
/// R8, R9; contracts/contratos-publicos.md):
/// <list type="bullet">
/// <item>aprovado: o recebível suspenso vira cancelado; o débito do pedido fica;</item>
/// <item>recusado ou expirado: o recebível suspenso é retomado; o débito é devolvido;</item>
/// <item>aprovação tardia e estorno iniciado pela bandeira: o pendente vira cancelado e o já recebido é debitado, com
/// dívida se faltar saldo.</item>
/// </list>
/// </summary>
internal sealed partial class ReacaoEstorno(
    ICobrancaRepositorio cobrancas,
    IRecebivelRepositorio recebiveis,
    IMovimentacaoContas movimentacao,
    TimeProvider relogio,
    ILogger<ReacaoEstorno> logger) : IReacaoEstorno
{
    private readonly Dictionary<ReferenciaCobranca, RecebivelBloqueado> _bloqueados = [];

    public async Task PrepararAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken)
    {
        var id = CobrancaId.De(cobranca.Valor);
        _ = await cobrancas.BloquearAsync(id, cancellationToken)
            ?? throw new InvalidOperationException($"Cobrança {cobranca} não encontrada.");
        if (await recebiveis.BloquearDaCobrancaAsync(id, cancellationToken) is { } bloqueado)
        {
            _bloqueados[cobranca] = bloqueado;
        }
    }

    public async Task ConcluirAsync(DecisaoEstorno decisao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decisao);
        var bloqueado = _bloqueados.GetValueOrDefault(decisao.Cobranca)
            ?? await recebiveis.BloquearDaCobrancaAsync(CobrancaId.De(decisao.Cobranca.Valor), cancellationToken)
            ?? throw new InvalidOperationException($"A cobrança {decisao.Cobranca} não tem recebível.");
        var recebivel = bloqueado.Recebivel;
        var agora = relogio.AgoraEmMicrossegundos();
        var efeito = await recebiveis.ObterEstornoAsync(decisao.Estorno, cancellationToken);

        if (decisao.Estado == EstadoEstorno.Aprovado)
        {
            efeito = efeito is null
                ? await AprovarSemPedidoAsync(decisao, bloqueado, agora, cancellationToken)
                : await AprovarAsync(decisao, efeito, bloqueado, agora, cancellationToken);
        }
        else if (efeito is null)
        {
            LogSemEfeito(logger, decisao.Estorno.Valor, decisao.Estado);
            return;
        }
        else if (efeito.Forma == FormaEstornoCobranca.RecebivelSuspenso)
        {
            if (recebivel.Suspenso)
            {
                recebivel.Retomar();
            }
        }
        else if (efeito.OrigemDevolucao is null)
        {
            await movimentacao.CreditarAsync(efeito.Devolver(recebivel.CarteiraId, bloqueado.DescricaoCobranca, agora), cancellationToken);
        }

        efeito.Concluir(agora);
        LogConcluido(logger, decisao.Estorno.Valor, decisao.Estado, decisao.Tardia, efeito.Forma);
    }

    /// <summary>Estorno iniciado pela bandeira: não houve pedido, então o efeito nasce aqui.</summary>
    private async Task<EstornoCobranca> AprovarSemPedidoAsync(DecisaoEstorno decisao, RecebivelBloqueado bloqueado, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var recebivel = bloqueado.Recebivel;
        EstornoCobranca efeito;
        if (recebivel.ValorRecebido > 0)
        {
            efeito = EstornoCobranca.Debito(decisao.Estorno, recebivel, agora);
            await movimentacao.DebitarOuEndividarAsync(efeito.MovimentoDoDebito(recebivel.CarteiraId, bloqueado.DescricaoCobranca, agora), cancellationToken);
        }
        else
        {
            efeito = EstornoCobranca.Suspensao(decisao.Estorno, recebivel, agora);
            if (recebivel.Situacao == SituacaoRecebivel.Pendente)
            {
                recebivel.Cancelar();
            }
        }

        recebiveis.Adicionar(efeito);
        return efeito;
    }

    private async Task<EstornoCobranca> AprovarAsync(
        DecisaoEstorno decisao, EstornoCobranca efeito, RecebivelBloqueado bloqueado, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var recebivel = bloqueado.Recebivel;
        if (recebivel.Situacao == SituacaoRecebivel.Pendente)
        {
            recebivel.Cancelar();
        }
        else if (decisao.Tardia && recebivel.ValorRecebido > 0 && efeito.OrigemDebitoTardio is null)
        {
            // Depois da expiração o débito foi devolvido ou o recebível retomado e pago: debita de novo, com dívida.
            await movimentacao.DebitarOuEndividarAsync(
                efeito.DebitarTardiamente(recebivel.CarteiraId, recebivel.ValorRecebido, bloqueado.DescricaoCobranca, agora), cancellationToken);
        }

        return efeito;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Decisão {Estado} do estorno {EstornoId} sem efeito registrado no cobrador")]
    private static partial void LogSemEfeito(ILogger logger, Guid estornoId, EstadoEstorno estado);

    [LoggerMessage(Level = LogLevel.Information, Message = "Estorno {EstornoId} concluído no cobrador: {Estado}, tardio {Tardia}, forma {Forma}")]
    private static partial void LogConcluido(ILogger logger, Guid estornoId, EstadoEstorno estado, bool tardia, FormaEstornoCobranca forma);
}
