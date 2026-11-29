using System.Text.Json;

namespace Bank.Infrastructure.Mensageria.Contratos;

/// <summary>
/// Opções de JSON dos eventos publicados pelo núcleo antigo (specs/020-modulo-transferencias, research R5): camelCase,
/// UTF-8, nulos serializados como <c>null</c>. São os mesmos padrões do formato de <c>transferencia.concluida</c>, que
/// agora pertence ao contrato de Transferências.
/// </summary>
internal static class JsonEventos
{
    public static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);
}
