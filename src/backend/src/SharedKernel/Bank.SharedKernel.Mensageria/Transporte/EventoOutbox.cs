using System.Diagnostics;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.SharedKernel.Mensageria.Transporte;

/// <summary>
/// Evento de integração gravado na mesma transação da operação (Transactional Outbox —
/// constituição, Princípio IV; specs/006-transferencias, research R9). A publicação no RabbitMQ
/// é feita pelo despachante do Worker, que preenche <see cref="PublicadoEm"/> após a confirmação do
/// broker (specs/010-mensageria-rabbitmq, research R4).
/// </summary>
internal sealed class EventoOutbox
{
    private EventoOutbox()
    {
    }

    public EventoId Id { get; private set; }

    public string Tipo { get; private set; } = string.Empty;

    public int Versao { get; private set; }

    /// <summary>Payload JSON (camelCase) conforme contracts/ do evento.</summary>
    public string Payload { get; private set; } = string.Empty;

    public DateTimeOffset OcorridoEm { get; private set; }

    public DateTimeOffset? PublicadoEm { get; private set; }

    /// <summary>
    /// <c>traceparent</c> W3C ativo na gravação, para o despachante continuar o trace da operação
    /// mesmo publicando depois (specs/010-mensageria-rabbitmq, FR-005, research R6).
    /// </summary>
    public string? TraceParent { get; private set; }

    /// <summary><c>tracestate</c> W3C ativo na gravação, quando houver.</summary>
    public string? TraceState { get; private set; }

    /// <summary>Única alteração permitida depois da gravação: a confirmação do broker (FR-002).</summary>
    public void MarcarPublicado(DateTimeOffset publicadoEm)
    {
        PublicadoEm ??= publicadoEm;
    }

    /// <summary>
    /// Registro do outbox de um evento de integração já serializado pelo contexto dono do formato
    /// (specs/020-modulo-transferencias, research R4), com o contexto de trace ativo (specs/010-mensageria-rabbitmq,
    /// FR-005): o <c>traceparent</c> só é guardado no formato W3C.
    /// </summary>
    public static EventoOutbox De(EventoDeIntegracao evento)
    {
        ArgumentNullException.ThrowIfNull(evento);

        return Novo(evento.Id, evento.Tipo, evento.Versao, evento.Payload, evento.OcorridoEm);
    }

    private static EventoOutbox Novo(EventoId id, string tipo, int versao, string payload, DateTimeOffset ocorridoEm)
    {
        var atividade = Activity.Current;
        var w3c = atividade is { IdFormat: ActivityIdFormat.W3C };

        return new EventoOutbox
        {
            Id = id,
            Tipo = tipo,
            Versao = versao,
            Payload = payload,
            OcorridoEm = ocorridoEm,
            TraceParent = w3c ? atividade!.Id : null,
            TraceState = w3c && !string.IsNullOrEmpty(atividade!.TraceStateString) ? atividade.TraceStateString : null,
        };
    }
}
