using System.Text.Json;

namespace Bank.Modulos.Cobrancas.Contratos;

/// <summary>
/// Payload do evento <c>cobranca.expirada</c> v1 (specs/030-cobrancas-recebidas, contracts/eventos.md §2): o prazo da
/// cobrança direcionada terminou sem resposta, gravado na transação da expiração. Sem descrição nem documento.
/// <see cref="OcorridoEm"/> é o processamento, não o fim do prazo. A ordem das propriedades é a do contrato.
/// </summary>
public sealed record CobrancaExpiradaV1
{
    /// <summary>Tipo da mensagem no outbox, na routing key e no cabeçalho <c>type</c>.</summary>
    public const string Tipo = "cobranca.expirada";

    /// <summary>Versão do schema (a propriedade <see cref="Versao"/> ocupa o nome).</summary>
    public const int VersaoAtual = 1;

    /// <summary>Valor fixo do campo <c>tipoEvento</c>.</summary>
    public const string TipoEventoValor = "CobrancaExpirada";

    /// <summary>Única moeda do Bank.</summary>
    public const string MoedaBrl = "BRL";

    public CobrancaExpiradaV1(
        Guid eventoId, Guid cobrancaId, Guid lojistaUsuarioId, Guid destinatarioUsuarioId, string destinatarioNome, decimal valor, DateOnly validaAte,
        DateTimeOffset ocorridoEm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinatarioNome);

        (EventoId, CobrancaId, LojistaUsuarioId, DestinatarioUsuarioId, DestinatarioNome, Valor, ValidaAte, OcorridoEm) =
            (eventoId, cobrancaId, lojistaUsuarioId, destinatarioUsuarioId, destinatarioNome, valor, validaAte, ocorridoEm);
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

    /// <summary>Último dia em que a cobrança valia, em Brasília.</summary>
    public DateOnly ValidaAte { get; }

    public DateTimeOffset OcorridoEm { get; }

    public string Serializar() => JsonSerializer.Serialize(this, Json);
}
