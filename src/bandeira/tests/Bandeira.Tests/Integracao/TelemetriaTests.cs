using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net.Http.Json;
using Bandeira.Api.Application.Autorizacoes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static Bandeira.Tests.Integracao.ApiBandeira;

namespace Bandeira.Tests.Integracao;

/// <summary>Captura logs (todas as categorias e níveis) da bandeira de teste.</summary>
public sealed class BandeiraComLogsFactory : BandeiraFactory
{
    public ConcurrentQueue<string> Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(servicos => servicos.AddLogging(l => l
            .SetMinimumLevel(LogLevel.Trace)
            .AddProvider(new ProvedorDeLogsEmMemoria(Logs))));
    }

    private sealed class ProvedorDeLogsEmMemoria(ConcurrentQueue<string> destino) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Registro(destino, categoryName);

        public void Dispose()
        {
        }

        private sealed class Registro(ConcurrentQueue<string> destino, string categoria) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var estado = state is IEnumerable<KeyValuePair<string, object?>> pares ? string.Join(';', pares.Select(p => $"{p.Key}={p.Value}")) : string.Empty;
                destino.Enqueue($"{categoria}|{formatter(state, exception)}|{estado}|{exception}");
            }
        }
    }
}

/// <summary>Trace, métricas e dados sensíveis na bandeira (T090 a T092, parte da bandeira; R12, SC-008).</summary>
public class TelemetriaTests(BandeiraComLogsFactory factory) : IClassFixture<BandeiraComLogsFactory>, IDisposable
{
    private readonly ConcurrentBag<Activity> _atividades = [];
    private readonly ConcurrentBag<(string Nome, long Valor, KeyValuePair<string, object?>[] Tags)> _medicoes = [];
    private readonly ActivityListener _ouvinteTraces = new();
    private readonly MeterListener _ouvinteMetricas = new();

    public void Dispose()
    {
        _ouvinteTraces.Dispose();
        _ouvinteMetricas.Dispose();
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    private void Ouvir()
    {
        _ouvinteTraces.ShouldListenTo = fonte => fonte.Name is "Microsoft.AspNetCore" or "Bandeira";
        _ouvinteTraces.Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded;
        _ouvinteTraces.ActivityStopped = _atividades.Add;
        ActivitySource.AddActivityListener(_ouvinteTraces);

        _ouvinteMetricas.InstrumentPublished = (instrumento, ouvinte) =>
        {
            if (instrumento.Meter.Name == "Bandeira")
            {
                ouvinte.EnableMeasurementEvents(instrumento);
            }
        };
        _ouvinteMetricas.SetMeasurementEventCallback<long>((instrumento, valor, tags, _) => _medicoes.Add((instrumento.Name, valor, tags.ToArray())));
        _ouvinteMetricas.Start();
    }

    [Fact]
    public async Task SpanDoServidor_EhFilhoDoTraceparentRecebido()
    {
        Ouvir();
        var traceId = ActivityTraceId.CreateRandom();
        var pai = ActivitySpanId.CreateRandom();
        using var requisicao = new HttpRequestMessage(HttpMethod.Get, $"/v1/cartoes/{Guid.NewGuid()}");
        requisicao.Headers.Add("traceparent", $"00-{traceId}-{pai}-01");

        using var resposta = await factory.ClienteBank.SendAsync(requisicao, TestContext.Current.CancellationToken);

        var servidor = Assert.Single(_atividades, a => a.Source.Name == "Microsoft.AspNetCore" && a.TraceId == traceId);
        Assert.Equal(pai, servidor.ParentSpanId);
    }

    [Fact]
    public async Task Metricas_AutorizacoesExpiradasTardiasEAvisos()
    {
        Ouvir();
        var numero = NovoNumero();
        var cartao = await RegistrarAsync(factory.ClienteBank, numero, 1000.00m, 100.00m);
        var cartaoId = Id(cartao, "cartaoId");
        var aprovada = await AutorizarAsync(factory.ClienteBank, numero, 300.00m);
        await AutorizarAsync(factory.ClienteBank, numero, 5000.00m);
        factory.Relogio.Avancar(TimeSpan.FromMinutes(15));
        await factory.NoEscopoAsync<ExpirarReservas, int>(e => e.ExecutarAsync(100, CancellationToken.None));
        using (await PostAsync(factory.ClienteBank, $"/v1/autorizacoes/{Id(aprovada, "autorizacaoId")}/confirmacao", null))
        {
        }

        var fatura = Guid.NewGuid();
        using (await PostAsync(factory.ClienteBank, $"/v1/cartoes/{cartaoId}/pagamentos-fatura", new { faturaId = fatura, valor = 100.00m, moeda = "BRL" }, fatura))
        {
        }

        using (await PostAsync(factory.ClienteBank, $"/v1/cartoes/{cartaoId}/inadimplencias", new { faturaId = fatura }, fatura))
        {
        }

        _ouvinteMetricas.RecordObservableInstruments();
        Assert.Contains(_medicoes, m => m.Nome == "bandeira.autorizacoes" && Tag(m.Tags, "resultado") == "aprovada");
        Assert.Contains(_medicoes, m => m.Nome == "bandeira.autorizacoes" && Tag(m.Tags, "motivo") == "limite-insuficiente");
        Assert.Contains(_medicoes, m => m.Nome == "bandeira.reservas.expiradas");
        Assert.Contains(_medicoes, m => m.Nome == "bandeira.confirmacoes.tardias");
        Assert.Contains(_medicoes, m => m.Nome == "bandeira.avisos" && Tag(m.Tags, "tipo") == "pagamento-fatura");
        Assert.Contains(_medicoes, m => m.Nome == "bandeira.avisos" && Tag(m.Tags, "tipo") == "inadimplencia" && Tag(m.Tags, "repetido") == "True");
    }

    [Fact]
    public async Task NumeroCompleto_NaoApareceEmLogsNemSpans()
    {
        Ouvir();
        var numero = NovoNumero();
        await RegistrarAsync(factory.ClienteBank, numero, 1000.00m);
        await AutorizarAsync(factory.ClienteBank, numero, 10.00m);
        await AutorizarAsync(factory.ClienteBank, numero, 5000.00m);
        using (var invalida = await PostAsync(factory.ClienteBank, "/v1/autorizacoes", CorpoAutorizacao(numero, 0.00m), Guid.NewGuid()))
        {
            await invalida.Content.ReadFromJsonAsync<object>(TestContext.Current.CancellationToken);
        }

        Assert.NotEmpty(factory.Logs);
        Assert.Contains(factory.Logs, l => l.Contains(numero[^4..], StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs, l => l.Contains(numero, StringComparison.Ordinal));
        Assert.DoesNotContain(_atividades.SelectMany(a => a.TagObjects.Select(t => $"{t.Key}={t.Value}").Append(a.DisplayName)),
            texto => texto.Contains(numero, StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs, l => l.Contains(BandeiraFactory.ChaveBank, StringComparison.Ordinal));
    }

    private static string? Tag(KeyValuePair<string, object?>[] tags, string nome) =>
        tags.FirstOrDefault(t => t.Key == nome).Value?.ToString();
}
