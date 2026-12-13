using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Cobrancas.Contratos;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Notifica a destinatária de uma cobrança direcionada (specs/028-notificacoes-clientes, US5; FR-027): sem destinatário
/// (cobrança por link), só registra a métrica <c>sem-destinatario</c>; com destinatário, verifica-o em Identidade, aplica
/// a 2ª camada de idempotência e grava <see cref="TipoNotificacaoCliente.NovaCobranca"/> na transação do consumidor.
/// </summary>
internal sealed class NotificarCobrancaEmitida(
    NotificacoesAoCliente notificacoes,
    IConsultasIdentidade identidade,
    TimeProvider relogio) : INotificadorCobrancaEmitida
{
    public async Task NotificarAsync(NotificacaoCobrancaEmitida notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        if (notificacao.DestinatarioUsuarioId is not { } destinatario)
        {
            notificacoes.IgnorarSemDestinatario(notificacao.EventoId, CobrancaEmitidaV1.Tipo);
            return;
        }

        if (await notificacoes.JaExisteAsync(notificacao.EventoId, destinatario, TipoNotificacaoCliente.NovaCobranca, cancellationToken))
        {
            return;
        }

        await DestinatariosNotificacao.GarantirExistemAsync(identidade, [destinatario], cancellationToken);

        await notificacoes.GravarAsync(
            NotificacaoCliente.NovaCobranca(
                notificacao.EventoId, destinatario, notificacao.CobrancaId.Valor, notificacao.Valor, notificacao.LojistaNome, relogio.GetUtcNow()),
            cancellationToken);
    }
}
