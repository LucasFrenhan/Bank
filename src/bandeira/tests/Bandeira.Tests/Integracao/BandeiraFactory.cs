using System.Net.Http.Json;
using System.Text.Json;
using Bandeira.Tests.Apoio;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Bandeira.Tests.Integracao;

/// <summary>Um contêiner PostgreSQL 18 por execução; cada fábrica recebe um banco próprio dentro dele.</summary>
public static class PostgresCompartilhado
{
    public const string Imagem = "postgres:18.7-alpine";

    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(IniciarAsync);

    public static async Task<string> CriarConnectionStringAsync()
    {
        var container = await Container.Value;
        return new NpgsqlConnectionStringBuilder(container.GetConnectionString())
        {
            Database = $"bandeira_testes_{Guid.NewGuid():N}",
        }.ConnectionString;
    }

    private static async Task<PostgreSqlContainer> IniciarAsync()
    {
        var container = new PostgreSqlBuilder(Imagem).WithCommand("-c", "max_connections=300").Build();
        await container.StartAsync();
        return container;
    }
}

/// <summary>
/// A bandeira real com banco próprio (T008): emissores de teste <c>bank</c> e <c>outro</c>, chave de
/// impressão de teste, rotina de expiração desligada (os testes a chamam) e relógio ajustável.
/// </summary>
public class BandeiraFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ChaveBank = "chave-de-teste-do-bank-0123456789";
    public const string ChaveOutro = "chave-de-teste-do-outro-0123456789";
    public const string ChaveImpressao = "chave-de-impressao-de-teste-0123456789abcdef";
    public const string ChaveOperador = "chave-de-teste-do-operador-0123456789";

    private string _connectionString = string.Empty;

    public RelogioAjustavel Relogio { get; } = new();

    public string ConnectionString => _connectionString;

    public HttpClient ClienteBank => Cliente(ChaveBank);

    public HttpClient ClienteOutro => Cliente(ChaveOutro);

    public HttpClient ClienteSemChave => CreateClient();

    public HttpClient ClienteOperador => Cliente(ChaveOperador);

    public async ValueTask InitializeAsync() => _connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();

    public HttpClient Cliente(string chave)
    {
        var cliente = CreateClient();
        cliente.DefaultRequestHeaders.Add("X-Api-Key", chave);
        return cliente;
    }

    /// <summary>Executa um serviço da bandeira num escopo próprio (casos de uso que a rotina chama).</summary>
    public async Task<T> NoEscopoAsync<TServico, T>(Func<TServico, Task<T>> acao)
        where TServico : notnull
    {
        ArgumentNullException.ThrowIfNull(acao);
        await using var escopo = Services.CreateAsyncScope();
        return await acao(escopo.ServiceProvider.GetRequiredService<TServico>());
    }

    public async Task<T?> EscalarAsync<T>(string sql)
    {
        await using var conexao = new NpgsqlConnection(_connectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        var valor = await comando.ExecuteScalarAsync();
        return valor is null or DBNull ? default : (T)valor;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Bandeira", _connectionString);
        builder.UseSetting("Persistencia:AplicarMigracoesNaInicializacao", "true");
        builder.UseSetting("Autenticacao:Emissores:0:Codigo", "bank");
        builder.UseSetting("Autenticacao:Emissores:0:Chaves:0", ChaveBank);
        builder.UseSetting("Autenticacao:Emissores:1:Codigo", "outro");
        builder.UseSetting("Autenticacao:Emissores:1:Chaves:0", ChaveOutro);
        builder.UseSetting("Bandeira:ChaveImpressao", ChaveImpressao);
        builder.UseSetting("Autenticacao:Operador:Chaves:0", ChaveOperador);
        builder.UseSetting("Bandeira:Expiracao:Habilitada", "false");
        builder.UseSetting("Bandeira:Estorno:Habilitada", "false");
        builder.ConfigureTestServices(servicos => servicos.AddSingleton<TimeProvider>(Relogio));
    }
}

/// <summary>Chamadas do contrato usadas pelos testes.</summary>
public static class ApiBandeira
{
    private static int _sequencia = Random.Shared.Next(1_000_000);

    /// <summary>Número novo de 16 dígitos da rede (4 visa, 5 mastercard), único na execução.</summary>
    public static string NovoNumero(string rede = "visa")
    {
        var sequencia = Interlocked.Increment(ref _sequencia);
        var prefixo = rede == "visa" ? "4" : "5";
        return prefixo + Random.Shared.NextInt64(100_000, 999_999).ToString("D6", System.Globalization.CultureInfo.InvariantCulture)
            + sequencia.ToString("D9", System.Globalization.CultureInfo.InvariantCulture)[^9..];
    }

    public static object CorpoRegistro(string numero, decimal limiteTotal = 2000.00m, decimal limiteUtilizado = 0.00m, Guid[]? faturasEmAtraso = null, string? rede = null, string validade = "11/31") => new
    {
        numero,
        rede = rede ?? (numero[0] == '4' ? "visa" : "mastercard"),
        validade,
        limiteTotal,
        limiteUtilizado,
        moeda = "BRL",
        faturasEmAtraso = faturasEmAtraso ?? [],
    };

    public static Task<HttpResponseMessage> PostAsync(HttpClient cliente, string rota, object? corpo, Guid? chave = null)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        var requisicao = new HttpRequestMessage(HttpMethod.Post, rota) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        if (chave is { } c)
        {
            requisicao.Headers.Add("Idempotency-Key", c.ToString());
        }

        return cliente.SendAsync(requisicao, TestContext.Current.CancellationToken);
    }

    /// <summary>Registra um cartão e devolve o corpo da resposta.</summary>
    public static async Task<JsonElement> RegistrarAsync(HttpClient cliente, string numero, decimal limiteTotal = 2000.00m, decimal limiteUtilizado = 0.00m, Guid[]? faturasEmAtraso = null, string validade = "11/31")
    {
        using var resposta = await PostAsync(cliente, "/v1/cartoes", CorpoRegistro(numero, limiteTotal, limiteUtilizado, faturasEmAtraso, validade: validade), Guid.NewGuid());
        Assert.Equal(System.Net.HttpStatusCode.Created, resposta.StatusCode);
        return await resposta.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    public static object CorpoAutorizacao(string numero, decimal valor, string validade = "11/31", int parcelas = 1, string estabelecimento = "Loja Exemplo") => new
    {
        numero,
        validade,
        valor,
        moeda = "BRL",
        estabelecimento,
        parcelas,
    };

    public static async Task<JsonElement> AutorizarAsync(HttpClient cliente, string numero, decimal valor, Guid? chave = null, string validade = "11/31")
    {
        using var resposta = await PostAsync(cliente, "/v1/autorizacoes", CorpoAutorizacao(numero, valor, validade), chave ?? Guid.NewGuid());
        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        return await resposta.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    public static async Task<JsonElement> ConsultarAsync(HttpClient cliente, Guid cartaoId)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        using var resposta = await cliente.GetAsync(new Uri($"/v1/cartoes/{cartaoId}", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        return await resposta.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    public static async Task<JsonElement> AssertProblemaAsync(HttpResponseMessage resposta, System.Net.HttpStatusCode status, string codigo)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        Assert.Equal(status, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        var corpo = await resposta.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("urn:bandeira:problema:" + codigo, corpo.GetProperty("type").GetString());
        Assert.False(string.IsNullOrEmpty(corpo.GetProperty("traceId").GetString()));
        return corpo;
    }

    public static decimal Disponivel(JsonElement corpo) => corpo.GetProperty("limite").GetProperty("disponivel").GetDecimal();

    public static long Versao(JsonElement corpo) => corpo.GetProperty("limite").GetProperty("versao").GetInt64();

    public static Guid Id(JsonElement corpo, string campo) => corpo.GetProperty(campo).GetGuid();
}
