using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Notifica o titular de uma fatura fechada (specs/028-notificacoes-clientes, US4; FR-009, FR-011): verifica o titular em
/// Identidade, aplica a 2ª camada de idempotência e grava <see cref="TipoNotificacaoCliente.FaturaFechada"/> na transação
/// do consumidor.
/// </summary>
internal sealed class NotificarFaturaLiberada(
    NotificacoesAoCliente notificacoes,
    IConsultasIdentidade identidade,
    TimeProvider relogio) : INotificadorFaturaLiberada
{
    public async Task NotificarAsync(NotificacaoFatura notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        if (await notificacoes.JaExisteAsync(notificacao.EventoId, notificacao.TitularUsuarioId, TipoNotificacaoCliente.FaturaFechada, cancellationToken))
        {
            return;
        }

        await DestinatariosNotificacao.GarantirExistemAsync(identidade, [notificacao.TitularUsuarioId], cancellationToken);

        await notificacoes.GravarAsync(
            NotificacaoCliente.FaturaFechada(
                notificacao.EventoId, notificacao.TitularUsuarioId, notificacao.FaturaId.Valor, notificacao.UltimosDigitosCartao,
                notificacao.Competencia, notificacao.Valor, notificacao.Vencimento, relogio.GetUtcNow()),
            cancellationToken);
    }
}
