using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bank.Modulos.Cobrancas.Contratos;

/// <summary>
/// Payload do evento <c>cobranca.emitida</c> v1 (specs/028-notificacoes-clientes, contracts/eventos.md §1; research R8):
/// toda emissão, por link ou direcionada, na transação da emissão. <see cref="DestinatarioUsuarioId"/> é omitido na
/// cobrança por link. Sem descrição: é texto livre do lojista e não entra na notificação. Identificadores como
/// <see cref="Guid"/>; a ordem das propriedades é a do contrato.
/// </summary>
public sealed record CobrancaEmitidaV1
{
    /// <summary>Tipo da mensagem no outbox, na routing key e no cabeçalho <c>type</c>.</summary>
    public const string Tipo = "cobranca.emitida";

    /// <summary>Versão do schema (a propriedade <see cref="Versao"/> ocupa o nome).</summary>
    public const int VersaoAtual = 1;

    /// <summary>Valor fixo do campo <c>tipoEvento</c>.</summary>
    public const string TipoEventoValor = "CobrancaEmitida";

    /// <summary>Única moeda do Bank.</summary>
    public const string MoedaBrl = "BRL";

    public CobrancaEmitidaV1(Guid eventoId, Guid cobrancaId, Guid lojistaUsuarioId, string lojistaNome, Guid? destinatarioUsuarioId, decimal valor, DateTimeOffset ocorridoEm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lojistaNome);

        (EventoId, CobrancaId, LojistaUsuarioId, LojistaNome, DestinatarioUsuarioId, Valor, OcorridoEm) =
            (eventoId, cobrancaId, lojistaUsuarioId, lojistaNome, destinatarioUsuarioId, valor, ocorridoEm);
    }

    /// <summary>camelCase, UTF-8 (mesmos padrões dos outros eventos).</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);

    public Guid EventoId { get; }

    public string TipoEvento { get; } = TipoEventoValor;

    public int Versao { get; } = VersaoAtual;

    public Guid CobrancaId { get; }

    public Guid LojistaUsuarioId { get; }

    public string LojistaNome { get; }

    /// <summary>Só na cobrança direcionada; omitido quando nulo.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? DestinatarioUsuarioId { get; }

    public decimal Valor { get; }

    public string Moeda { get; } = MoedaBrl;

    public DateTimeOffset OcorridoEm { get; }

    public string Serializar() => JsonSerializer.Serialize(this, Json);
}
