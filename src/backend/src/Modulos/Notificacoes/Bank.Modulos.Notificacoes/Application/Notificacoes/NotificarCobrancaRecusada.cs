using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Avisa o lojista de que a destinatária recusou a cobrança (specs/030-cobrancas-recebidas, US3; FR-021), com a 2ª camada
/// de idempotência e a gravação na transação do consumidor. A PF, que fez a ação, não é notificada.
/// </summary>
internal sealed class NotificarCobrancaRecusada(
    NotificacoesAoCliente notificacoes,
    IConsultasIdentidade identidade,
    TimeProvider relogio) : INotificadorCobrancaRecusada
{
    public async Task NotificarAsync(NotificacaoEncerramentoCobranca notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        var lojista = notificacao.LojistaUsuarioId;
        if (await notificacoes.JaExisteAsync(notificacao.EventoId, lojista, TipoNotificacaoCliente.CobrancaRecusada, cancellationToken))
        {
            return;
        }

        await DestinatariosNotificacao.GarantirExistemAsync(identidade, [lojista], cancellationToken);

        await notificacoes.GravarAsync(
            NotificacaoCliente.CobrancaRecusada(
                notificacao.EventoId, lojista, notificacao.CobrancaId.Valor, notificacao.Valor, notificacao.ContraparteNome, relogio.GetUtcNow()),
            cancellationToken);
    }
}
