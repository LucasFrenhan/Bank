using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bandeira.Api.Application.Autorizacoes;
using Bandeira.Tests.Integracao;

namespace Bandeira.Tests.Contrato;

/// <summary>
/// Teste de contrato da bandeira (T021; FR-034, R13): cada exemplo de
/// <c>specs/025-bandeira-externa/contracts/exemplos</c> roda contra a API real, num banco novo, e a
/// resposta tem que bater com o exemplo (formato em <c>exemplos/README.md</c>).
/// </summary>
public partial class ExemplosContratoTests
{
    /// <summary>Operações cobertas; todas as do contrato v1 já estão implementadas.</summary>
    private static readonly string[] OperacoesHabilitadas =
        ["registrar", "consultar", "sem-chave", "autorizar", "confirmar", "pagamento-fatura", "inadimplencia",
            "estorno", "avisos-estorno", "liberacao"]; // specs/027-pagamento-parcial-estorno

    private static readonly string Pasta = Path.Combine(AppContext.BaseDirectory, "Exemplos");

    public static TheoryData<string> Exemplos()
    {
        var dados = new TheoryData<string>();
        foreach (var arquivo in Directory.GetFiles(Pasta, "*.json").Order(StringComparer.Ordinal))
        {
            var nome = Path.GetFileNameWithoutExtension(arquivo);
            if (OperacoesHabilitadas.Contains(nome[..nome.IndexOf('.', StringComparison.Ordinal)]))
            {
                dados.Add(nome);
            }
        }

        return dados;
    }

    [Fact]
    public void TodosOsExemplos_EstaoHabilitados() =>
        Assert.Equal(Directory.GetFiles(Pasta, "*.json").Length, Exemplos().Count);

    [Theory]
    [MemberData(nameof(Exemplos))]
    public async Task Exemplo_BateComAApi(string nome)
    {
        using var documento = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(Pasta, nome + ".json"), TestContext.Current.CancellationToken));
        var exemplo = documento.RootElement;
        await using var factory = new BandeiraFactory();
        await ((IAsyncLifetime)factory).InitializeAsync();
        using var cliente = factory.CreateClient();
        var variaveis = new Dictionary<string, string>();

        if (exemplo.TryGetProperty("preparacao", out var preparacao))
        {
            foreach (var passo in preparacao.EnumerateArray())
            {
                if (passo.TryGetProperty("acao", out var acao))
                {
                    Assert.Equal("expirar-reservas-vencidas", acao.GetString());
                    factory.Relogio.Avancar(TimeSpan.FromMinutes(15));
                    await factory.NoEscopoAsync<ExpirarReservas, int>(e => e.ExecutarAsync(100, CancellationToken.None));
                    continue;
                }

                using var respostaPreparacao = await EnviarAsync(cliente, passo, variaveis);
                Assert.True(respostaPreparacao.IsSuccessStatusCode, $"preparação de {nome}: {(int)respostaPreparacao.StatusCode}");
                Capturar(await respostaPreparacao.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), variaveis);
            }
        }

        using var resposta = await EnviarAsync(cliente, exemplo.GetProperty("requisicao"), variaveis);

        var esperada = exemplo.GetProperty("resposta");
        Assert.Equal(esperada.GetProperty("status").GetInt32(), (int)resposta.StatusCode);
        if (esperada.TryGetProperty("corpo", out var corpo))
        {
            using var real = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            var erros = new List<string>();
            Comparar(corpo, real.RootElement, "$", erros);
            Assert.True(erros.Count == 0, $"{nome}:{Environment.NewLine}{string.Join(Environment.NewLine, erros)}");
        }
    }

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient cliente, JsonElement requisicao, Dictionary<string, string> variaveis)
    {
        var rota = Substituir(requisicao.GetProperty("rota").GetString()!, variaveis);
        using var mensagem = new HttpRequestMessage(new HttpMethod(requisicao.GetProperty("metodo").GetString()!), rota);
        if (requisicao.TryGetProperty("cabecalhos", out var cabecalhos))
        {
            foreach (var cabecalho in cabecalhos.EnumerateObject())
            {
                var valor = cabecalho.Value.GetString()!;
                mensagem.Headers.Add(cabecalho.Name, valor switch
                {
                    "$chave" => BandeiraFactory.ChaveBank,
                    "$chave-operador" => BandeiraFactory.ChaveOperador,
                    _ => valor,
                });
            }
        }

        if (requisicao.TryGetProperty("corpo", out var corpo))
        {
            mensagem.Content = new StringContent(corpo.GetRawText(), Encoding.UTF8, "application/json");
        }

        return await cliente.SendAsync(mensagem, TestContext.Current.CancellationToken);
    }

    private static string Substituir(string rota, Dictionary<string, string> variaveis) =>
        Variavel().Replace(rota, m => variaveis.TryGetValue(m.Groups[1].Value, out var valor) ? valor : m.Value);

    private static void Capturar(string json, Dictionary<string, string> variaveis)
    {
        using var documento = JsonDocument.Parse(json);
        foreach (var campo in new[] { "cartaoId", "autorizacaoId", "estornoId" })
        {
            if (documento.RootElement.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String)
            {
                variaveis[campo] = valor.GetString()!;
            }
        }
    }

    /// <summary>Compara o esperado com o real; marcadores <c>$...</c> pelo formato (exemplos/README.md).</summary>
    internal static void Comparar(JsonElement esperado, JsonElement real, string caminho, List<string> erros)
    {
        if (esperado.ValueKind == JsonValueKind.String && esperado.GetString() is { Length: > 1 } texto && texto[0] == '$')
        {
            if (!Marcador(texto, real))
            {
                erros.Add($"{caminho}: esperado {texto}, veio {real.GetRawText()}");
            }

            return;
        }

        switch (esperado.ValueKind)
        {
            case JsonValueKind.Object when real.ValueKind == JsonValueKind.Object:
                foreach (var campo in esperado.EnumerateObject())
                {
                    var presente = real.TryGetProperty(campo.Name, out var valor);
                    if (campo.Value.ValueKind == JsonValueKind.String && campo.Value.GetString() == "$ausente")
                    {
                        if (presente)
                        {
                            erros.Add($"{caminho}.{campo.Name}: devia estar ausente, veio {valor.GetRawText()}");
                        }
                    }
                    else if (!presente)
                    {
                        erros.Add($"{caminho}.{campo.Name}: ausente");
                    }
                    else
                    {
                        Comparar(campo.Value, valor, $"{caminho}.{campo.Name}", erros);
                    }
                }

                break;
            case JsonValueKind.Array when real.ValueKind == JsonValueKind.Array && esperado.GetArrayLength() == real.GetArrayLength():
                var i = 0;
                foreach (var (e, r) in esperado.EnumerateArray().Zip(real.EnumerateArray()))
                {
                    Comparar(e, r, $"{caminho}[{i++}]", erros);
                }

                break;
            case JsonValueKind.Number when real.ValueKind == JsonValueKind.Number:
                if (esperado.GetDecimal() != real.GetDecimal())
                {
                    erros.Add($"{caminho}: esperado {esperado.GetRawText()}, veio {real.GetRawText()}");
                }

                break;
            default:
                if (esperado.ValueKind != real.ValueKind || esperado.GetRawText() != real.GetRawText())
                {
                    erros.Add($"{caminho}: esperado {esperado.GetRawText()}, veio {real.GetRawText()}");
                }

                break;
        }
    }

    private static bool Marcador(string marcador, JsonElement real) => marcador switch
    {
        "$uuid" => real.ValueKind == JsonValueKind.String && Guid.TryParse(real.GetString(), out _),
        "$data-hora" => real.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(real.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            && (real.GetString()!.EndsWith('Z') || real.GetString()!.Contains('+', StringComparison.Ordinal)),
        "$codigo-autorizacao" => real.ValueKind == JsonValueKind.String && CodigoAutorizacao().IsMatch(real.GetString()!),
        "$inteiro" => real.ValueKind == JsonValueKind.Number && real.TryGetInt64(out _),
        _ => real.ValueKind == JsonValueKind.String && real.GetString() == marcador,
    };

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Variavel();

    [GeneratedRegex("^[A-Z0-9]{6}$")]
    private static partial Regex CodigoAutorizacao();
}
