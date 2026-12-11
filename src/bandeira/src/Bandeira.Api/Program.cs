using System.Text.Json.Serialization;
using Bandeira.Api.Application.Observabilidade;
using Bandeira.Api.Endpoints;
using Bandeira.Api.Endpoints.Autenticacao;
using Bandeira.Api.Infrastructure;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;

// Serviço de bandeira (specs/025-bandeira-externa, R1 a R3, R10 a R12). Só HTTPS: o endpoint e o
// certificado vêm de Kestrel:Endpoints e Kestrel:Certificates:Default (appsettings / Compose).
var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddOpenTelemetry(logging =>
{
    logging.IncludeFormattedMessage = true;
    logging.IncludeScopes = true;
});
var telemetria = builder.Services.AddOpenTelemetry()
    .ConfigureResource(recurso => recurso.AddService("bandeira"))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation(opcoes => opcoes.Filter = contexto => !contexto.Request.Path.StartsWithSegments("/health", StringComparison.Ordinal))
        .AddSource(MetricasBandeira.NomeFonte))
    .WithMetrics(metricas => metricas
        .AddAspNetCoreInstrumentation()
        .AddMeter(MetricasBandeira.NomeMedidor))
    .WithLogging();
if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    telemetria.UseOtlpExporter();
}

builder.Services.ConfigureHttpJsonOptions(opcoes =>
    opcoes.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);
builder.Services.AddProblemDetails(opcoes => opcoes.CustomizeProblemDetails = Problemas.Completar);
builder.Services.AddOpenApi();

builder.Services.AddOptions<EmissoresOptions>().Bind(builder.Configuration.GetSection(EmissoresOptions.Secao)).ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<EmissoresOptions>, ValidarEmissores>();
builder.Services.AddScoped<EmissorAtual>();
builder.Services.AddBandeira(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsProduction())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthChecks("/health");
app.UseWhen(
    contexto => contexto.Request.Path.StartsWithSegments("/v1", StringComparison.OrdinalIgnoreCase),
    v1 => v1.UseMiddleware<AutenticacaoPorChave>());
app.UseWhen(
    contexto => contexto.Request.Path.StartsWithSegments("/operacao", StringComparison.OrdinalIgnoreCase),
    operacao => operacao.UseMiddleware<AutenticacaoOperador>());
app.MapRotasV1();
app.MapRotasOperacao();

await app.AplicarMigracoesAsync();
await app.RunAsync();

/// <summary>Exposto para os testes de integração (<c>WebApplicationFactory</c>).</summary>
public partial class Program;
