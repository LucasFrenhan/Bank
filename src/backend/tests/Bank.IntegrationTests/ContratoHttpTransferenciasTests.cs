using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bank.IntegrationTests;

/// <summary>
/// Contrato HTTP de Transferências igual ao da <c>main</c> antes da extração (specs/020-modulo-transferencias, FR-003,
/// SC-002; research R7): o recorte das cinco rotas de <c>/api/v1/transferencias</c> e dos esquemas que elas usam no
/// documento OpenAPI é comparado, com as chaves ordenadas, ao recorte versionado em
/// <c>Contratos/openapi-transferencias.main.json</c>.
/// </summary>
public class ContratoHttpTransferenciasTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static readonly string[] Caminhos =
    [
        "/api/v1/transferencias",
        "/api/v1/transferencias/destinatarios/consultar",
        "/api/v1/transferencias/extrato",
        "/api/v1/transferencias/limites",
        "/api/v1/transferencias/{transferenciaId}",
    ];

    private static readonly string[] Esquemas =
    [
        "ComprovanteResposta", "ConsultaDestinatarioRequisicao", "ContraparteResposta", "DestinatarioResposta", "ExtratoResposta",
        "HttpValidationProblemDetails", "ItemExtratoResposta", "LimitesResposta", "PagadorResposta", "ProblemDetails",
        "RecebedorResposta", "TransferenciaRequisicao",
    ];

    [Fact]
    public async Task DocumentoOpenApi_RecorteDeTransferencias_IgualAoDaMain()
    {
        using var client = factory.CreateClient();
        var documento = JsonNode.Parse(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken))!;

        var atual = new JsonObject
        {
            ["paths"] = new JsonObject(Caminhos.Select(c => KeyValuePair.Create(c, documento["paths"]![c]?.DeepClone()))),
            ["schemas"] = new JsonObject(Esquemas.Select(e => KeyValuePair.Create(e, documento["components"]!["schemas"]![e]?.DeepClone()))),
        };
        var esperado = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Contratos", "openapi-transferencias.main.json"), TestContext.Current.CancellationToken))!;

        Assert.Equal(Normalizar(esperado), Normalizar(atual));
    }

    private static string Normalizar(JsonNode no) => Ordenar(no)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    private static JsonNode? Ordenar(JsonNode? no) => no switch
    {
        JsonObject objeto => new JsonObject(objeto.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Ordenar(p.Value)))),
        JsonArray lista => new JsonArray([.. lista.Select(Ordenar)]),
        _ => no?.DeepClone(),
    };
}
