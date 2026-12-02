using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.IntegrationTests;

/// <summary>
/// TLS entre o Bank e a bandeira (specs/025-bandeira-externa, R10, FR-031a; T093). Um Kestrel mínimo do teste, em HTTPS,
/// com certificados gerados aqui (o Bank não referencia a bandeira); ele registra se recebeu algum corpo.
/// </summary>
public sealed class TlsBandeiraTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _pasta = Path.Combine(Path.GetTempPath(), $"tls-bandeira-{Guid.NewGuid():N}");
    private readonly List<WebApplication> _servidores = [];
    private int _corposRecebidos;
    private string? _traceparent;

    public ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_pasta);
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var servidor in _servidores)
        {
            await servidor.DisposeAsync();
        }

        Directory.Delete(_pasta, recursive: true);
    }

    private static X509Certificate2 CriarAc(string nome)
    {
        using var chave = RSA.Create(2048);
        var pedido = new CertificateRequest($"CN={nome}", chave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        pedido.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        pedido.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        return pedido.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-90), DateTimeOffset.UtcNow.AddYears(1));
    }

    private static X509Certificate2 CriarServidor(X509Certificate2 ac, DateTimeOffset inicio, DateTimeOffset fim)
    {
        using var chave = RSA.Create(2048);
        var pedido = new CertificateRequest("CN=localhost", chave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        pedido.CertificateExtensions.Add(san.Build());
        pedido.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var assinado = pedido.Create(ac, inicio, fim, RandomNumberGenerator.GetBytes(8));
        using var comChave = assinado.CopyWithPrivateKey(chave);
        return X509CertificateLoader.LoadPkcs12(comChave.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable);
    }

    private string SalvarAc(X509Certificate2 ac)
    {
        var caminho = Path.Combine(_pasta, $"ac-{Guid.NewGuid():N}.crt");
        File.WriteAllText(caminho, ac.ExportCertificatePem());
        return caminho;
    }

    /// <summary>Sobe um HTTPS mínimo na porta livre e devolve a URL.</summary>
    private async Task<Uri> SubirAsync(X509Certificate2 certificado)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseKestrel(k => k.Listen(IPAddress.IPv6Any, 0, l => l.UseHttps(certificado)));
        var app = builder.Build();
        app.MapPost("/v1/autorizacoes", async (HttpRequest requisicao) =>
        {
            _traceparent = requisicao.Headers["traceparent"].ToString();
            using var leitor = new StreamReader(requisicao.Body);
            if ((await leitor.ReadToEndAsync()).Length > 0)
            {
                Interlocked.Increment(ref _corposRecebidos);
            }

            return Results.Problem(statusCode: 500);
        });
        await app.StartAsync(Ct);
        _servidores.Add(app);
        var endereco = app.Urls.First();
        return new Uri(new Uri(endereco).GetLeftPart(UriPartial.Scheme) + "localhost:" + new Uri(endereco).Port);
    }

    private static (IBandeira Bandeira, LogsCapturados Logs, ServiceProvider Provedor) Cliente(Uri url, string? ac)
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cartoes:Bandeira:Url"] = url.ToString(),
            ["Cartoes:Bandeira:ChaveApi"] = "chave-de-teste",
            ["Cartoes:Bandeira:CertificadoAc"] = ac,
            ["Cartoes:Bandeira:NovasTentativas"] = "0",
        }).Build();
        var logs = new LogsCapturados();
        var servicos = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuracao)
            .AddLogging(l => l.AddProvider(logs))
            .AddMetrics()
            .AddSingleton<Bank.Modulos.Cartoes.Application.Observabilidade.MetricasCartoes>();
        servicos.AddClienteBandeira();
        var provedor = servicos.BuildServiceProvider();
        return (provedor.GetRequiredService<IBandeira>(), logs, provedor);
    }

    private static PedidoAutorizacaoBandeira Pedido() =>
        new(Guid.NewGuid(), NumeroCartao.Criar("4000123412341234").Valor, "11/31", 10m, "Loja", 1);

    [Fact]
    public async Task AcConfigurada_ConexaoAceita()
    {
        using var ac = CriarAc("AC do teste");
        var certificado = CriarServidor(ac, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var url = await SubirAsync(certificado);
        var (bandeira, _, provedor) = Cliente(url, SalvarAc(ac));
        await using var _ = provedor;

        var resposta = await bandeira.AutorizarAsync(Pedido(), Ct);

        // O servidor de teste responde 500: a conexão TLS passou e o corpo chegou.
        Assert.Equal("http-500", Assert.IsType<BandeiraIndisponivel>(resposta).Causa);
        Assert.Equal(1, _corposRecebidos);
    }

    /// <summary>O cliente real continua o trace de quem chama (specs/025-bandeira-externa, FR-029, SC-007; T090).</summary>
    [Fact]
    public async Task Chamada_LevaOTraceparentDeQuemChama()
    {
        using var ac = CriarAc("AC do teste");
        var certificado = CriarServidor(ac, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var url = await SubirAsync(certificado);
        var (bandeira, _, provedor) = Cliente(url, SalvarAc(ac));
        await using var _ = provedor;
        using var atividade = new System.Diagnostics.Activity("pagamento de cobrança").SetIdFormat(System.Diagnostics.ActivityIdFormat.W3C).Start();

        await bandeira.AutorizarAsync(Pedido(), Ct);

        Assert.Contains(atividade.TraceId.ToString(), _traceparent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OutraAc_Indisponivel_SemEnviarOCorpo()
    {
        using var ac = CriarAc("AC do teste");
        using var outra = CriarAc("Outra AC");
        var certificado = CriarServidor(ac, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var url = await SubirAsync(certificado);
        var (bandeira, logs, provedor) = Cliente(url, SalvarAc(outra));
        await using var _ = provedor;

        var resposta = await bandeira.AutorizarAsync(Pedido(), Ct);

        Assert.IsType<BandeiraIndisponivel>(resposta);
        Assert.Equal(0, _corposRecebidos);
        Assert.Contains(logs.Mensagens, m => m.Contains("Certificado da bandeira recusado", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CertificadoVencido_DaAcConfigurada_Indisponivel_ComOMotivoNoLog()
    {
        using var ac = CriarAc("AC do teste");
        var vencido = CriarServidor(ac, DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(-1));
        var url = await SubirAsync(vencido);
        var (bandeira, logs, provedor) = Cliente(url, SalvarAc(ac));
        await using var _ = provedor;

        var resposta = await bandeira.AutorizarAsync(Pedido(), Ct);

        Assert.IsType<BandeiraIndisponivel>(resposta);
        Assert.Equal(0, _corposRecebidos);
        Assert.Contains(logs.Mensagens, m => m.Contains("NotTimeValid", StringComparison.Ordinal));
    }

    [Fact]
    public void UrlHttp_FalhaNaValidacaoDasOpcoes() =>
        Assert.Throws<OptionsValidationException>(() => Cliente(new Uri("http://localhost:1"), null));

    /// <summary>Guarda as mensagens de log formatadas.</summary>
    private sealed class LogsCapturados : ILoggerProvider
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Mensagens { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Registro(Mensagens);

        public void Dispose()
        {
        }

        private sealed class Registro(System.Collections.Concurrent.ConcurrentQueue<string> destino) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                destino.Enqueue(formatter(state, exception));
        }
    }
}
