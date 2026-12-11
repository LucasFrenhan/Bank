using Bank.SharedKernel.Mensageria.Transporte;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Bank.Worker.Observability;

/// <summary>
/// Traces, métricas e logs do Worker via OpenTelemetry/OTLP (constituição, Princípio VI;
/// specs/010-mensageria-rabbitmq, FR-024, research R10). O endpoint vem de
/// <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>; nos testes, os exportadores em memória são acrescentados.
/// </summary>
public static class TelemetriaWorker
{
    public const string NomeServico = "bank-worker";

    /// <summary>Meter das notificações (módulo Notificações).</summary>
    public const string MeterNotificacoes = Bank.Modulos.Notificacoes.ModuloNotificacoes.NomeMedidor;

    public static WebApplicationBuilder AddTelemetriaWorker(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        var openTelemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(recurso => recurso.AddService(NomeServico))
            .WithTracing(tracing => tracing
                .AddSource(TelemetriaMensageria.Nome)
                .AddSource(Bank.Modulos.Cartoes.ModuloCartoes.NomeFonteProcessamento) // rotina de cartões (specs/021-modulo-cartoes, R9)
                .AddHttpClientInstrumentation() // chamadas à bandeira continuam o trace do outbox (specs/025-bandeira-externa, R12)
                .AddSource(Bank.Modulos.Cobrancas.ModuloCobrancas.NomeFonteProcessamento)) // rotina de recebíveis; mesmo nome, repetido é ignorado (specs/022-modulo-cobrancas, R10)
            .WithMetrics(metricas => metricas
                .AddMeter("System.Runtime")
                .AddMeter(TelemetriaMensageria.Nome)
                .AddMeter(MeterNotificacoes)
                .AddMeter(Bank.Modulos.Cartoes.ModuloCartoes.NomeMedidor) // chamadas à bandeira (specs/025-bandeira-externa, R12)
                .AddMeter("Polly") // circuit breaker do cliente da bandeira
                .AddHttpClientInstrumentation()
                .AddMeter(Bank.Modulos.Cartoes.ModuloCartoes.NomeMedidorProcessamento)
                .AddMeter(Bank.Modulos.Cobrancas.ModuloCobrancas.NomeMedidorProcessamento)
                .AddMeter(Bank.Modulos.Identidade.Contratos.TelemetriaIdentidade.NomeMeter) // limpeza das sessões (spec 016)
                .AddMeter(Bank.Modulos.Contas.ModuloContas.NomeMedidor)) // dívidas da carteira (specs/027-pagamento-parcial-estorno, R10)
            .WithLogging();

        if (!builder.Environment.IsEnvironment("Testing"))
        {
            openTelemetry.UseOtlpExporter();
        }

        return builder;
    }
}
