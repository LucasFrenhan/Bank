using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Notifica pagador e lojista de uma cobrança paga (specs/014-cartao-credito-cobrancas, US7; FR-035), com as
/// mesmas garantias de <see cref="NotificarTransferenciaConcluida"/>: grava na transação do consumidor, e log e
/// métrica saem sem nome nem dados de cartão. Desde a specs/028-notificacoes-clientes (US3; research R3), grava na mesma
/// transação a notificação <see cref="TipoNotificacaoCliente.PagamentoCobrancaAprovado"/> só para o lojista, com a
/// idempotência separada por tipo de registro e os textos de auditoria iguais (FR-014).
/// </summary>
internal sealed partial class NotificarCobrancaPaga(
    MetricasNotificacoes metricas,
    INotificacoesAuditoria notificacoes,
    NotificacoesAoCliente notificacoesAoCliente,
    IConsultasIdentidade identidade,
    TimeProvider relogio,
    ILogger<NotificarCobrancaPaga> logger) : INotificadorCobranca
{
    public const string PapelPagador = NotificarTransferenciaConcluida.PapelPagador;
    public const string PapelLojista = "lojista";

    public async Task NotificarAsync(NotificacaoCobranca notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        // 2ª camada de idempotência, por tipo de registro: a 1ª é eventos_processados, no consumidor (spec 011, R3; spec 028, R2).
        var auditoriaExiste = await notificacoes.ExistemParaEventoAsync(notificacao.EventoId, cancellationToken);
        var clienteExiste = await notificacoesAoCliente.JaExisteAsync(
            notificacao.EventoId, notificacao.LojistaUsuarioId, TipoNotificacaoCliente.PagamentoCobrancaAprovado, cancellationToken);
        if (auditoriaExiste && clienteExiste)
        {
            LogJaRegistradas(logger, notificacao.EventoId.Valor);
            return;
        }

        await DestinatariosNotificacao.GarantirExistemAsync(
            identidade, [notificacao.PagadorUsuarioId, notificacao.LojistaUsuarioId], cancellationToken);

        var agora = relogio.GetUtcNow();
        if (!auditoriaExiste)
        {
            await GravarAuditoriaAsync(notificacao, agora, cancellationToken);
        }

        if (!clienteExiste)
        {
            await notificacoesAoCliente.GravarAsync(
                NotificacaoCliente.PagamentoCobrancaAprovado(
                    notificacao.EventoId, notificacao.LojistaUsuarioId, notificacao.CobrancaId.Valor, notificacao.Valor, agora),
                cancellationToken);
        }
    }

    private async Task GravarAuditoriaAsync(NotificacaoCobranca notificacao, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var comprovante = NotificacaoAuditoria.ComprovanteCobranca(
            notificacao.EventoId, notificacao.PagadorUsuarioId, notificacao.Valor, notificacao.LojistaNome, agora);
        var aviso = NotificacaoAuditoria.CobrancaPaga(notificacao.EventoId, notificacao.LojistaUsuarioId, notificacao.Valor, agora);

        await notificacoes.AdicionarAsync([comprovante, aviso], cancellationToken);

        LogNotificacao(logger, PapelPagador, notificacao.PagadorUsuarioId.Valor, notificacao.EventoId.Valor, notificacao.CobrancaId.Valor, notificacao.Valor);
        metricas.RegistrarEnviada(PapelPagador);

        LogNotificacao(logger, PapelLojista, notificacao.LojistaUsuarioId.Valor, notificacao.EventoId.Valor, notificacao.CobrancaId.Valor, notificacao.Valor);
        metricas.RegistrarEnviada(PapelLojista);
    }

    [LoggerMessage(EventId = 5110, EventName = "NotificacaoCobranca", Level = LogLevel.Information,
        Message = "Notificação de cobrança paga para o {Papel} {UsuarioId}: evento {EventoId}, cobrança {CobrancaId}, valor {Valor}")]
    private static partial void LogNotificacao(ILogger logger, string papel, Guid usuarioId, Guid eventoId, Guid cobrancaId, decimal valor);

    [LoggerMessage(EventId = 5111, EventName = "NotificacoesDeCobrancaJaRegistradas", Level = LogLevel.Debug,
        Message = "Notificações do evento {EventoId} já registradas; nada a gravar")]
    private static partial void LogJaRegistradas(ILogger logger, Guid eventoId);
}
