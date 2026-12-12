using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bank.IntegrationTests;

/// <summary>
/// Contrato HTTP de Cartões e Faturas igual ao da <c>main</c> antes da extração (specs/021-modulo-cartoes, FR-003,
/// SC-002; research R14): o recorte das rotas de <c>/api/v1/cartoes</c> e <c>/api/v1/faturas</c> e dos esquemas que
/// elas usam (com um só <c>BandeiraResposta</c>, também usado pelas cobranças) no documento OpenAPI é comparado, com as
/// chaves ordenadas, ao recorte versionado em <c>Contratos/openapi-cartoes.main.json</c>.
/// </summary>
public class ContratoHttpCartoesTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static readonly string[] Caminhos =
    [
        "/api/v1/cartoes",
        "/api/v1/cartoes/meu",
        "/api/v1/cartoes/meu/dados",
        "/api/v1/cartoes/meu/opcoes-parcelamento", // specs/026-parcelamento-compras
        "/api/v1/faturas",
        "/api/v1/faturas/{competencia}",
        "/api/v1/faturas/{competencia}/pagar",
        "/api/v1/faturas/{competencia}/simulacao-pagamento", // specs/027-pagamento-parcial-estorno
    ];

    private static readonly string[] Esquemas =
    [
        "BandeiraResposta", "CartaoResposta", "DadosCartaoResposta", "EstornoLancamentoResposta", "FaturaDetalhadaResposta", "FaturaResposta",
        "HttpValidationProblemDetails", "LancamentoFaturaResposta", "OpcaoParcelamentoResposta", "OpcoesParcelamentoResposta", "PaginaFaturasResposta",
        "PagarFaturaRequisicao", "ProblemDetails", "SimulacaoPagamentoResposta", "SolicitarCartaoRequisicao",
    ];

    [Fact]
    public async Task DocumentoOpenApi_RecorteDeCartoesEFaturas_CompativelComAMain()
    {
        using var client = factory.CreateClient();
        var documento = JsonNode.Parse(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken))!;

        var atual = new JsonObject
        {
            ["paths"] = new JsonObject(Caminhos.Select(c => KeyValuePair.Create(c, documento["paths"]![c]?.DeepClone()))),
            ["schemas"] = new JsonObject(Esquemas.Select(e => KeyValuePair.Create(e, documento["components"]!["schemas"]![e]?.DeepClone()))),
        };
        var esperado = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Contratos", "openapi-cartoes.main.json"), TestContext.Current.CancellationToken))!;

        // Mudanças compatíveis (specs/025-bandeira-externa, FR-036): tudo o que a main publicava continua igual; campos,
        // rotas e respostas novos são permitidos.
        var diferencas = new List<string>();
        ContratoCompativel.Conferir(esperado, atual, "$", diferencas);
        Assert.True(diferencas.Count == 0, Normalizar(atual) + Environment.NewLine + string.Join(Environment.NewLine, diferencas));
    }

    /// <summary>Um só esquema de bandeira, compartilhado por Cartões e Cobranças (research R14).</summary>
    [Fact]
    public async Task DocumentoOpenApi_UmSoEsquemaDeBandeira()
    {
        using var client = factory.CreateClient();
        var documento = JsonNode.Parse(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken))!;

        var esquemas = documento["components"]!["schemas"]!.AsObject().Select(p => p.Key);
        Assert.Equal(["BandeiraResposta"], esquemas.Where(e => e.StartsWith("BandeiraResposta", StringComparison.Ordinal)));
    }

    private static string Normalizar(JsonNode no) => Ordenar(no)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    private static JsonNode? Ordenar(JsonNode? no) => no switch
    {
        JsonObject objeto => new JsonObject(objeto.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Ordenar(p.Value)))),
        JsonArray lista => new JsonArray([.. lista.Select(Ordenar)]),
        _ => no?.DeepClone(),
    };
}
