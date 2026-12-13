using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Gravação de uma notificação ao cliente pelos consumidores (specs/028-notificacoes-clientes, FR-005–FR-015; research
/// R2, R12): 2ª camada de idempotência por evento, destinatário e tipo, gravação na transação do consumidor, métrica e
/// log com ids e tipo, nunca com nome, documento ou texto.
/// </summary>
internal sealed partial class NotificacoesAoCliente(
    INotificacoesCliente notificacoes,
    MetricasNotificacoes metricas,
    ILogger<NotificacoesAoCliente> logger)
{
    /// <summary>Se a notificação do evento para o destinatário e o tipo já existe; se sim, conta como reentrega.</summary>
    public async Task<bool> JaExisteAsync(EventoId eventoId, UsuarioId usuarioId, TipoNotificacaoCliente tipo, CancellationToken cancellationToken)
    {
        if (!await notificacoes.ExisteAsync(eventoId, usuarioId, tipo, cancellationToken))
        {
            return false;
        }

        metricas.RegistrarClienteIgnorada(MetricasNotificacoes.MotivoReentrega);
        LogJaExiste(logger, tipo, eventoId.Valor);
        return true;
    }

    public async Task GravarAsync(NotificacaoCliente notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        await notificacoes.AdicionarAsync(notificacao, cancellationToken);

        var tipo = notificacao.Tipo.ToString();
        metricas.RegistrarClienteCriada(tipo);
        LogCriada(logger, tipo, notificacao.UsuarioId.Valor, notificacao.EventoId.Valor, notificacao.RecursoId.Valor);
    }

    /// <summary>Evento sem destinatário de notificação (cobrança por link): nada a gravar.</summary>
    public void IgnorarSemDestinatario(EventoId eventoId, string tipoEvento)
    {
        metricas.RegistrarClienteIgnorada(MetricasNotificacoes.MotivoSemDestinatario);
        LogSemDestinatario(logger, tipoEvento, eventoId.Valor);
    }

    [LoggerMessage(EventId = 5120, EventName = "NotificacaoClienteCriada", Level = LogLevel.Information,
        Message = "Notificação {Tipo} para o usuário {UsuarioId}: evento {EventoId}, recurso {RecursoId}")]
    private static partial void LogCriada(ILogger logger, string tipo, Guid usuarioId, Guid eventoId, Guid recursoId);

    [LoggerMessage(EventId = 5121, EventName = "NotificacaoClienteJaRegistrada", Level = LogLevel.Debug,
        Message = "Notificação {Tipo} do evento {EventoId} já registrada; nada a gravar")]
    private static partial void LogJaExiste(ILogger logger, TipoNotificacaoCliente tipo, Guid eventoId);

    [LoggerMessage(EventId = 5122, EventName = "NotificacaoClienteSemDestinatario", Level = LogLevel.Debug,
        Message = "Evento {TipoEvento} {EventoId} sem destinatário de notificação ao cliente; nada a gravar")]
    private static partial void LogSemDestinatario(ILogger logger, string tipoEvento, Guid eventoId);
}
