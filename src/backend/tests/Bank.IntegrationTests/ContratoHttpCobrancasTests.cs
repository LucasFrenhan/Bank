using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bank.IntegrationTests;

/// <summary>
/// Contrato HTTP de Cobranças e Recebíveis igual ao da <c>main</c> antes da extração (specs/022-modulo-cobrancas,
/// FR-003, SC-002; research R15): o recorte das rotas de <c>/api/v1/cobrancas</c> e <c>/api/v1/recebiveis</c> e dos
/// esquemas que elas usam no documento OpenAPI é comparado, com as chaves ordenadas, ao recorte versionado em
/// <c>Contratos/openapi-cobrancas.main.json</c>.
/// </summary>
public class ContratoHttpCobrancasTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static readonly string[] Caminhos =
    [
        "/api/v1/cobrancas",
        "/api/v1/cobrancas/minhas",
        "/api/v1/cobrancas/recebidas", // specs/030-cobrancas-recebidas
        "/api/v1/cobrancas/codigo/{codigo}",
        "/api/v1/cobrancas/{cobrancaId}",
        "/api/v1/cobrancas/{cobrancaId}/cancelar",
        "/api/v1/cobrancas/{cobrancaId}/pagar",
        "/api/v1/cobrancas/{cobrancaId}/estorno", // specs/027-pagamento-parcial-estorno
        "/api/v1/cobrancas/{cobrancaId}/aprovar", // specs/028-notificacoes-clientes
        "/api/v1/cobrancas/{cobrancaId}/recusar", // specs/030-cobrancas-recebidas
        "/api/v1/recebiveis",
        "/api/v1/recebiveis/{recebivelId}",
        "/api/v1/recebiveis/{recebivelId}/antecipar",
    ];

    private static readonly string[] Esquemas =
    [
        "AprovarCobrancaRequisicao", "BandeiraResposta", "CobrancaResposta", "DestinatarioCobrancaResposta", "EmitirCobrancaRequisicao", "EstornoCobrancaResposta", "EstornoDisponivelResposta",
        "HttpValidationProblemDetails", "LojistaResposta",
        "PagamentoDaCobrancaResposta", "PagamentoResposta", "PagarCobrancaRequisicao", "PaginaCobrancasResposta",
        "PaginaRecebiveisResposta", "ProblemDetails", "RecebivelResposta", "UltimaRecusaResposta",
    ];

    [Fact]
    public async Task DocumentoOpenApi_RecorteDeCobrancasERecebiveis_CompativelComAMain()
    {
        using var client = factory.CreateClient();
        var documento = JsonNode.Parse(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken))!;

        var atual = new JsonObject
        {
            ["paths"] = new JsonObject(Caminhos.Select(c => KeyValuePair.Create(c, documento["paths"]![c]?.DeepClone()))),
            ["schemas"] = new JsonObject(Esquemas.Select(e => KeyValuePair.Create(e, documento["components"]!["schemas"]![e]?.DeepClone()))),
        };
        var esperado = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Contratos", "openapi-cobrancas.main.json"), TestContext.Current.CancellationToken))!;

        // Mudanças compatíveis (specs/025-bandeira-externa, FR-036): tudo o que a main publicava continua igual; campos,
        // rotas e respostas novos são permitidos.
        var diferencas = new List<string>();
        ContratoCompativel.Conferir(esperado, atual, "$", diferencas);
        Assert.True(diferencas.Count == 0, Normalizar(atual) + Environment.NewLine + string.Join(Environment.NewLine, diferencas));
    }

    /// <summary>Prazo e recusa só acrescentam campos opcionais (specs/030-cobrancas-recebidas, FR-027; T009).</summary>
    [Fact]
    public async Task CamposDaSpec030_SaoOpcionais()
    {
        using var client = factory.CreateClient();
        var documento = JsonNode.Parse(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken))!;

        foreach (var (esquema, campo) in new[] { ("EmitirCobrancaRequisicao", "prazoDias"), ("CobrancaResposta", "validaAte"), ("CobrancaResposta", "recusadaEm") })
        {
            var definicao = documento["components"]!["schemas"]![esquema]!;
            Assert.NotNull(definicao["properties"]![campo]);
            Assert.DoesNotContain(campo, definicao["required"]?.AsArray().Select(r => r!.GetValue<string>()) ?? []);
        }
    }

    private static string Normalizar(JsonNode no) => Ordenar(no)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    private static JsonNode? Ordenar(JsonNode? no) => no switch
    {
        JsonObject objeto => new JsonObject(objeto.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Ordenar(p.Value)))),
        JsonArray lista => new JsonArray([.. lista.Select(Ordenar)]),
        _ => no?.DeepClone(),
    };
}
