using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Avisa a destinatária de que a loja cancelou a cobrança (specs/030-cobrancas-recebidas, US4; FR-028). Na cobrança por
/// link não há a quem avisar: só a métrica <c>sem-destinatario</c>. O lojista, que fez a ação, não é notificado.
/// </summary>
internal sealed class NotificarCobrancaCancelada(
    NotificacoesAoCliente notificacoes,
    IConsultasIdentidade identidade,
    TimeProvider relogio) : INotificadorCobrancaCancelada
{
    public async Task NotificarAsync(NotificacaoEncerramentoCobranca notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        if (notificacao.DestinatarioUsuarioId is not { } destinatario)
        {
            notificacoes.IgnorarSemDestinatario(notificacao.EventoId, CobrancaCanceladaV1.Tipo);
            return;
        }

        if (await notificacoes.JaExisteAsync(notificacao.EventoId, destinatario, TipoNotificacaoCliente.CobrancaCancelada, cancellationToken))
        {
            return;
        }

        await DestinatariosNotificacao.GarantirExistemAsync(identidade, [destinatario], cancellationToken);

        await notificacoes.GravarAsync(
            NotificacaoCliente.CobrancaCancelada(
                notificacao.EventoId, destinatario, notificacao.CobrancaId.Valor, notificacao.Valor, notificacao.ContraparteNome, relogio.GetUtcNow()),
            cancellationToken);
    }
}
