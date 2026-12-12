using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Notifica pagador e recebedor de uma transferência concluída (specs/010-mensageria-rabbitmq,
/// FR-016, research R8; specs/011-notificacoes-auditoria, FR-001–FR-005, research R3, R6).
/// Grava o comprovante de envio (pagador) e o aviso de crédito (recebedor) em
/// <see cref="INotificacoesAuditoria"/>, na transação aberta pelo consumidor, e registra um log
/// estruturado e a métrica por destinatário, sem nome, descrição nem texto (FR-023 da 010). Não há
/// envio real: o canal é <see cref="CanalNotificacao.Simulado"/>. O envio real (e-mail, push) entra aqui.
/// Desde a specs/028-notificacoes-clientes (US2; research R3), grava na mesma transação a notificação
/// <see cref="TipoNotificacaoCliente.TransferenciaRecebida"/> para o recebedor; a idempotência é separada por tipo de
/// registro, e os textos de auditoria não mudam (FR-014).
/// </summary>
internal sealed partial class NotificarTransferenciaConcluida(
    MetricasNotificacoes metricas,
    INotificacoesAuditoria notificacoes,
    NotificacoesAoCliente notificacoesAoCliente,
    IConsultasIdentidade identidade,
    TimeProvider relogio,
    ILogger<NotificarTransferenciaConcluida> logger) : INotificadorTransferencia
{
    public const string PapelPagador = "pagador";
    public const string PapelRecebedor = "recebedor";

    public async Task NotificarAsync(NotificacaoTransferencia notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        // 2ª camada de idempotência, por tipo de registro (research R3; spec 028, R2): a 1ª é eventos_processados, no consumidor.
        var auditoriaExiste = await notificacoes.ExistemParaEventoAsync(notificacao.EventoId, cancellationToken);
        var clienteExiste = await notificacoesAoCliente.JaExisteAsync(
            notificacao.EventoId, notificacao.RecebedorUsuarioId, TipoNotificacaoCliente.TransferenciaRecebida, cancellationToken);
        if (auditoriaExiste && clienteExiste)
        {
            LogJaRegistradas(logger, notificacao.EventoId.Valor);
            return;
        }

        await DestinatariosNotificacao.GarantirExistemAsync(
            identidade, [notificacao.PagadorUsuarioId, notificacao.RecebedorUsuarioId], cancellationToken);

        var agora = relogio.GetUtcNow();
        if (!auditoriaExiste)
        {
            await GravarAuditoriaAsync(notificacao, agora, cancellationToken);
        }

        if (!clienteExiste)
        {
            await notificacoesAoCliente.GravarAsync(
                NotificacaoCliente.TransferenciaRecebida(
                    notificacao.EventoId, notificacao.RecebedorUsuarioId, notificacao.TransferenciaId.Valor, notificacao.Valor, notificacao.PagadorNome, agora),
                cancellationToken);
        }
    }

    private async Task GravarAuditoriaAsync(NotificacaoTransferencia notificacao, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var comprovante = NotificacaoAuditoria.ComprovanteEnvio(
            notificacao.EventoId, notificacao.PagadorUsuarioId, notificacao.Valor, notificacao.RecebedorNome, agora);
        var aviso = NotificacaoAuditoria.AvisoCredito(
            notificacao.EventoId, notificacao.RecebedorUsuarioId, notificacao.Valor, notificacao.PagadorNome, agora);

        await notificacoes.AdicionarAsync([comprovante, aviso], cancellationToken);

        // Depois da gravação; só o commit do consumidor falta (research R6).
        LogNotificacao(logger, PapelPagador, notificacao.PagadorUsuarioId.Valor, notificacao.EventoId.Valor, notificacao.TransferenciaId.Valor, notificacao.Valor);
        metricas.RegistrarEnviada(PapelPagador);

        LogNotificacao(logger, PapelRecebedor, notificacao.RecebedorUsuarioId.Valor, notificacao.EventoId.Valor, notificacao.TransferenciaId.Valor, notificacao.Valor);
        metricas.RegistrarEnviada(PapelRecebedor);
    }

    [LoggerMessage(EventId = 5100, EventName = "NotificacaoTransferencia", Level = LogLevel.Information,
        Message = "Notificação de transferência para o {Papel} {UsuarioId}: evento {EventoId}, transferência {TransferenciaId}, valor {Valor}")]
    private static partial void LogNotificacao(ILogger logger, string papel, Guid usuarioId, Guid eventoId, Guid transferenciaId, decimal valor);

    [LoggerMessage(EventId = 5101, EventName = "NotificacoesJaRegistradas", Level = LogLevel.Debug,
        Message = "Notificações do evento {EventoId} já registradas; nada a gravar")]
    private static partial void LogJaRegistradas(ILogger logger, Guid eventoId);
}
