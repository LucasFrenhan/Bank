using Bank.Api.Endpoints;
using Bank.Api.ErrorHandling;
using Bank.Api.Modulos;
using Bank.Api.Observability;
using Bank.Api.OpenApi;
using Bank.Api.Testing;
using Bank.SharedKernel.Mensageria;
using Bank.SharedKernel.Calendario;

// Raiz de composição: único ponto da API que conhece o bloco de mensageria e os módulos.
var builder = WebApplication.CreateBuilder(args);

builder.AddTelemetria();

builder.Services
    .AddMensageria(builder.Configuration)
    .AddMensageriaApi(builder.Configuration)
    .AddTratamentoDeErros()
    .AddDocumentacaoApi()
    .AddHealthEndpoints()
    .AddModulos(builder.Configuration);

var app = builder.Build();

// Falha na inicialização se o fuso de Brasília não existir (specs/009-limite-transferencia, R4).
_ = app.Services.GetRequiredService<CalendarioBrasilia>();

app.UseTratamentoDeErros();
app.UseAuthentication();
app.UseAuthorization();

app.MapDocumentacaoApi();
app.MapHealthEndpoints();
app.MapModulos(); // cadastro e autenticação (spec 024, R2) e /usuarios/me (spec 018, R9), /carteiras/minha (spec 019, R10), /transferencias (spec 020, R7), /cartoes e /faturas (spec 021, R14), /cobrancas e /recebiveis (spec 022)
app.MapTestEndpoints();

await app.RunAsync();

/// <summary>Exposto para os testes de integração (<c>WebApplicationFactory</c>).</summary>
public partial class Program;
