using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Notifica o titular de uma fatura perto do vencimento (specs/028-notificacoes-clientes, US4; FR-010, FR-011), com as
/// mesmas garantias de <see cref="NotificarFaturaLiberada"/>.
/// </summary>
internal sealed class NotificarFaturaAVencer(
    NotificacoesAoCliente notificacoes,
    IConsultasIdentidade identidade,
    TimeProvider relogio) : INotificadorLembreteVencimento
{
    public async Task NotificarAsync(NotificacaoFatura notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        if (await notificacoes.JaExisteAsync(notificacao.EventoId, notificacao.TitularUsuarioId, TipoNotificacaoCliente.FaturaAVencer, cancellationToken))
        {
            return;
        }

        await DestinatariosNotificacao.GarantirExistemAsync(identidade, [notificacao.TitularUsuarioId], cancellationToken);

        await notificacoes.GravarAsync(
            NotificacaoCliente.FaturaAVencer(
                notificacao.EventoId, notificacao.TitularUsuarioId, notificacao.FaturaId.Valor, notificacao.UltimosDigitosCartao,
                notificacao.Valor, notificacao.Vencimento, relogio.GetUtcNow()),
            cancellationToken);
    }
}
