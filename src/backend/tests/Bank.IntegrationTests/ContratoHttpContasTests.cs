using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bank.IntegrationTests;

/// <summary>
/// Contrato HTTP de Contas igual ao da <c>main</c> antes da extração (specs/019-modulo-contas, FR-008, SC-002; research
/// R10): o recorte de paths e esquemas da carteira e do extrato no documento OpenAPI é comparado, com as chaves
/// ordenadas, ao recorte versionado em <c>Contratos/openapi-contas.main.json</c>.
/// </summary>
public class ContratoHttpContasTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static readonly string[] Caminhos = ["/api/v1/carteiras/minha", "/api/v1/transferencias/extrato"];

    private static readonly string[] Esquemas =
    [
        "MinhaCarteiraResposta", "ContaBancariaResposta", "BancoResposta", "ExtratoResposta", "ItemExtratoResposta", "ContraparteResposta",
    ];

    [Fact]
    public async Task DocumentoOpenApi_RecorteDeContas_IgualAoDaMain()
    {
        using var client = factory.CreateClient();
        var documento = JsonNode.Parse(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken))!;

        var atual = new JsonObject
        {
            ["paths"] = new JsonObject(Caminhos.Select(c => KeyValuePair.Create(c, documento["paths"]![c]?.DeepClone()))),
            ["schemas"] = new JsonObject(Esquemas.Select(e => KeyValuePair.Create(e, documento["components"]!["schemas"]![e]?.DeepClone()))),
        };
        var esperado = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Contratos", "openapi-contas.main.json"), TestContext.Current.CancellationToken))!;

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
