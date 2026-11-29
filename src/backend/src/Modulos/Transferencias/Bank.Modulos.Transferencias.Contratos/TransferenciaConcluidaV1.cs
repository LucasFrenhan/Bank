using System.Text.Json;

namespace Bank.Modulos.Transferencias.Contratos;

/// <summary>
/// Mensagem <c>transferencia.concluida</c> v1, revisão de 2026-11-21
/// (specs/010-mensageria-rabbitmq/contracts/evento-transferencia-concluida.md). Transferências é dono do formato
/// (specs/020-modulo-transferencias, FR-012; research R5): publica pelo outbox e o leitor de Notificações o usa daqui.
/// Identificadores como <see cref="Guid"/>, sem tipos internos (issue #43). A ordem das propriedades é a do contrato.
/// </summary>
public sealed record TransferenciaConcluidaV1(
    Guid EventoId,
    string TipoEvento,
    int Versao,
    Guid TransferenciaId,
    Guid PagadorUsuarioId,
    string PagadorNome,
    Guid RecebedorUsuarioId,
    string RecebedorNome,
    decimal Valor,
    string? Descricao,
    DateTimeOffset OcorridoEm)
{
    /// <summary>Tipo da mensagem no outbox, na routing key e no cabeçalho <c>type</c>.</summary>
    public const string Tipo = "transferencia.concluida";

    /// <summary>Versão do schema (a propriedade <see cref="Versao"/> ocupa o nome, como em <c>CobrancaPagaV1</c>).</summary>
    public const int VersaoAtual = 1;

    /// <summary>Valor fixo do campo <c>tipoEvento</c>.</summary>
    public const string TipoEventoValor = "TransferenciaConcluida";

    /// <summary>camelCase, UTF-8; campos nulos serializados como <c>null</c>.</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);

    public string Serializar() => JsonSerializer.Serialize(this, Json);
}
