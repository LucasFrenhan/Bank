using System.Text.Json;

namespace Bank.Modulos.Cobrancas.Contratos;

/// <summary>
/// Payload do evento <c>cobranca.recusada</c> v1 (specs/030-cobrancas-recebidas, contracts/eventos.md §1): a destinatária
/// recusou a cobrança direcionada, gravado na transação da recusa. Sem descrição nem documento. A ordem das propriedades é
/// a do contrato.
/// </summary>
public sealed record CobrancaRecusadaV1
{
    /// <summary>Tipo da mensagem no outbox, na routing key e no cabeçalho <c>type</c>.</summary>
    public const string Tipo = "cobranca.recusada";

    /// <summary>Versão do schema (a propriedade <see cref="Versao"/> ocupa o nome).</summary>
    public const int VersaoAtual = 1;

    /// <summary>Valor fixo do campo <c>tipoEvento</c>.</summary>
    public const string TipoEventoValor = "CobrancaRecusada";

    /// <summary>Única moeda do Bank.</summary>
    public const string MoedaBrl = "BRL";

    public CobrancaRecusadaV1(
        Guid eventoId, Guid cobrancaId, Guid lojistaUsuarioId, Guid destinatarioUsuarioId, string destinatarioNome, decimal valor, DateTimeOffset ocorridoEm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinatarioNome);

        (EventoId, CobrancaId, LojistaUsuarioId, DestinatarioUsuarioId, DestinatarioNome, Valor, OcorridoEm) =
            (eventoId, cobrancaId, lojistaUsuarioId, destinatarioUsuarioId, destinatarioNome, valor, ocorridoEm);
    }

    /// <summary>camelCase, UTF-8 (mesmos padrões dos outros eventos).</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);

    public Guid EventoId { get; }

    public string TipoEvento { get; } = TipoEventoValor;

    public int Versao { get; } = VersaoAtual;

    public Guid CobrancaId { get; }

    public Guid LojistaUsuarioId { get; }

    public Guid DestinatarioUsuarioId { get; }

    public string DestinatarioNome { get; }

    public decimal Valor { get; }

    public string Moeda { get; } = MoedaBrl;

    public DateTimeOffset OcorridoEm { get; }

    public string Serializar() => JsonSerializer.Serialize(this, Json);
}
