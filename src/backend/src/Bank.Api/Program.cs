using Bank.Api.Endpoints;
using Bank.Api.ErrorHandling;
using Bank.Api.Modulos;
using Bank.Api.Observability;
using Bank.Api.OpenApi;
using Bank.Api.Testing;
using Bank.Application;
using Bank.Application.Transferencias;
using Bank.Infrastructure;

// Raiz de composição: único ponto da API que conhece a camada de infraestrutura.
var builder = WebApplication.CreateBuilder(args);

builder.AddTelemetria();

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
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
app.MapAutenticacaoEndpoints();
app.MapModulos(); // logo depois do cadastro: autenticação e /usuarios/me (spec 018, R9), depois /carteiras/minha (spec 019, R10)
app.MapTransferenciasEndpoints();
app.MapCartoesEndpoints();
app.MapCobrancasEndpoints();
app.MapFaturasEndpoints();
app.MapRecebiveisEndpoints();
app.MapTestEndpoints();

await app.RunAsync();

/// <summary>Exposto para os testes de integração (<c>WebApplicationFactory</c>).</summary>
public partial class Program;
