using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Avisa o lojista de que a cobrança expirou sem resposta (specs/030-cobrancas-recebidas, US5; FR-025), com a 2ª camada
/// de idempotência e a gravação na transação do consumidor. A PF não é notificada.
/// </summary>
internal sealed class NotificarCobrancaExpirada(
    NotificacoesAoCliente notificacoes,
    IConsultasIdentidade identidade,
    TimeProvider relogio) : INotificadorCobrancaExpirada
{
    public async Task NotificarAsync(NotificacaoEncerramentoCobranca notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        var lojista = notificacao.LojistaUsuarioId;
        if (await notificacoes.JaExisteAsync(notificacao.EventoId, lojista, TipoNotificacaoCliente.CobrancaExpirada, cancellationToken))
        {
            return;
        }

        await DestinatariosNotificacao.GarantirExistemAsync(identidade, [lojista], cancellationToken);

        await notificacoes.GravarAsync(
            NotificacaoCliente.CobrancaExpirada(
                notificacao.EventoId, lojista, notificacao.CobrancaId.Valor, notificacao.Valor, notificacao.ContraparteNome, relogio.GetUtcNow()),
            cancellationToken);
    }
}
