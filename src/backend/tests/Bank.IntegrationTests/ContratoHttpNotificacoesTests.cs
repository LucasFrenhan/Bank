using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bank.IntegrationTests;

/// <summary>
/// Contrato HTTP de Notificações (specs/028-notificacoes-clientes, contracts/bank-api.md §1; T014): o recorte das rotas de
/// <c>/api/v1/notificacoes</c> e dos esquemas que elas usam no documento OpenAPI é comparado ao recorte versionado em
/// <c>Contratos/openapi-notificacoes.main.json</c>; mudanças futuras só com acréscimos.
/// </summary>
public class ContratoHttpNotificacoesTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static readonly string[] Caminhos =
    [
        "/api/v1/notificacoes",
        "/api/v1/notificacoes/nao-lidas/contagem",
        "/api/v1/notificacoes/lidas",
        "/api/v1/notificacoes/{notificacaoId}/lida",
    ];

    private static readonly string[] Esquemas =
    [
        "ContagemNaoLidasResposta", "HttpValidationProblemDetails", "MarcadasResposta", "NotificacaoResposta",
        "PaginaNotificacoesResposta", "ProblemDetails", "RecursoResposta",
    ];

    [Fact]
    public async Task DocumentoOpenApi_RecorteDeNotificacoes_CompativelComOContrato()
    {
        using var client = factory.CreateClient();
        var documento = JsonNode.Parse(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken))!;

        var atual = new JsonObject
        {
            ["paths"] = new JsonObject(Caminhos.Select(c => KeyValuePair.Create(c, documento["paths"]![c]?.DeepClone()))),
            ["schemas"] = new JsonObject(Esquemas.Select(e => KeyValuePair.Create(e, documento["components"]!["schemas"]![e]?.DeepClone()))),
        };
        var esperado = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Contratos", "openapi-notificacoes.main.json"), TestContext.Current.CancellationToken))!;

        // Mudanças compatíveis (constituição, Princípio V): campos, rotas e respostas novos são permitidos.
        var diferencas = new List<string>();
        ContratoCompativel.Conferir(esperado, atual, "$", diferencas);
        Assert.True(diferencas.Count == 0, Normalizar(atual) + Environment.NewLine + string.Join(Environment.NewLine, diferencas));
    }

    private static string Normalizar(JsonNode no) => Ordenar(no)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    private static JsonNode? Ordenar(JsonNode? no) => no switch
    {
        JsonObject objeto => new JsonObject(objeto.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Ordenar(p.Value)))),
        JsonArray lista => new JsonArray([.. lista.Select(Ordenar)]),
        _ => no?.DeepClone(),
    };
}
