using Bank.Modulos.Transferencias.Application.Abstracoes;
using Bank.Modulos.Transferencias.Domain;
using Bank.Modulos.Transferencias.Infrastructure.Persistencia.Configuracoes;
using Bank.SharedKernel.Aplicacao;
using Generica = Bank.SharedKernel.Aplicacao.IUnidadeDeTrabalho;

namespace Bank.Modulos.Transferencias.Infrastructure.Persistencia;

/// <summary>
/// Transação de uma transferência (specs/006-transferencias, research R3) sobre a unidade de trabalho compartilhada
/// (specs/018-modulo-identidade, research R2; specs/019-modulo-contas, research R5): <c>ReadCommitted</c>, com as
/// carteiras bloqueadas e movimentadas pelo contrato de Contas e, aqui, a transferência e o evento, este pela saída de
/// eventos do Shared Kernel (specs/020-modulo-transferencias, research R4). Tudo é confirmado num único commit. A chave
/// de idempotência duplicada volta como <see cref="ResultadoConfirmacao.ChaveDuplicada"/>; qualquer outra restrição é
/// falha inesperada.
/// </summary>
internal sealed class UnidadeDeTransferencia(Generica generica, TransferenciasDbContext contexto, ISaidaDeEventos saidaDeEventos) : IUnidadeDeTransferencia
{
    public Task IniciarAsync(CancellationToken cancellationToken) => generica.IniciarAsync(cancellationToken);

    public void Adicionar(ExecucaoTransferencia execucao)
    {
        ArgumentNullException.ThrowIfNull(execucao);

        contexto.Transferencias.Add(execucao.Transferencia);
        saidaDeEventos.Adicionar(EventoIntegracaoTransferencia.De(execucao.Evento));
    }

    public async Task<ResultadoConfirmacao> ConfirmarAsync(CancellationToken cancellationToken)
    {
        var confirmacao = await generica.ConfirmarAsync(cancellationToken);
        return confirmacao.Restricao switch
        {
            null => ResultadoConfirmacao.Ok,
            TransferenciaConfiguracao.IndiceChave => ResultadoConfirmacao.ChaveDuplicada,
            var restricao => throw new InvalidOperationException($"Violação de unicidade inesperada na transferência: {restricao}."),
        };
    }

    public Task DesfazerAsync(CancellationToken cancellationToken) => generica.DesfazerAsync(cancellationToken);
}
