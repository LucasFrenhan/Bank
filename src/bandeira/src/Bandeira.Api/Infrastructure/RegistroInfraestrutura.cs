using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Application.Autorizacoes;
using Bandeira.Api.Application.Avisos;
using Bandeira.Api.Application.Cartoes;
using Bandeira.Api.Application.Estornos;
using Bandeira.Api.Application.Observabilidade;
using Bandeira.Api.Infrastructure.Estornos;
using Bandeira.Api.Infrastructure.Expiracao;
using Bandeira.Api.Infrastructure.Persistencia;
using Bandeira.Api.Infrastructure.Seguranca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Bandeira.Api.Infrastructure;

/// <summary>Composição da Application e da Infrastructure da bandeira.</summary>
internal static class RegistroInfraestrutura
{
    public const string ConnectionString = "Bandeira";

    /// <summary>Histórico no schema da bandeira: lido e gravado no mesmo lugar, inclusive ao reiniciar.</summary>
    public const string HistoricoMigracoes = "__EFMigrationsHistory";

    public static IServiceCollection AddBandeira(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<BandeiraDbContext>(opcoes => opcoes.UseNpgsql(
            configuration.GetConnectionString(ConnectionString)
                ?? throw new InvalidOperationException($"ConnectionStrings:{ConnectionString} não configurada."),
            npgsql => npgsql.MigrationsHistoryTable(HistoricoMigracoes, BandeiraDbContext.Schema)));

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<MetricasBandeira>();

        services.AddOptions<ChaveImpressaoOptions>().Bind(configuration.GetSection(ChaveImpressaoOptions.Secao)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<ChaveImpressaoOptions>, ValidarChaveImpressao>();
        services.AddSingleton<IImpressaoNumero, ImpressaoNumero>();

        services.AddScoped<ICartaoBandeiraRepositorio, CartaoBandeiraRepositorio>();
        services.AddScoped<IAutorizacaoBandeiraRepositorio, AutorizacaoBandeiraRepositorio>();
        services.AddScoped<IAvisosRepositorio, AvisosRepositorio>();
        services.AddScoped<IEstornoRepositorio, EstornoRepositorio>();
        services.AddScoped<IUnidadeDeTrabalho, UnidadeDeTrabalho>();

        services.AddScoped<RegistrarCartao>();
        services.AddScoped<ConsultarCartao>();
        services.AddScoped<AutorizarCompra>();
        services.AddScoped<ConfirmarAutorizacao>();
        services.AddScoped<ExpirarReservas>();
        services.AddScoped<RegistrarPagamentoFatura>();
        services.AddScoped<RegistrarInadimplencia>();
        services.AddScoped<LiberarLimite>();
        services.AddScoped<SolicitarEstorno>();
        services.AddScoped<DecidirEstorno>();
        services.AddScoped<IniciarEstornoOperador>();
        services.AddScoped<ListarEstornos>();
        services.AddScoped<ListarAvisosEstorno>();
        services.AddScoped<ConfirmarRecebimentoAviso>();

        services.Configure<ExpiracaoOptions>(configuration.GetSection(ExpiracaoOptions.Secao));
        services.AddHostedService<ExpiracaoReservasHospedada>();
        services.Configure<EstornoOptions>(configuration.GetSection(EstornoOptions.Secao));
        services.AddHostedService<AprovacaoAutomaticaHospedada>();

        services.AddHealthChecks().AddCheck<SaudeBanco>("banco");
        return services;
    }

    /// <summary>Aplica as migrations na partida quando <c>Persistencia:AplicarMigracoesNaInicializacao</c> for verdadeiro.</summary>
    public static async Task AplicarMigracoesAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue("Persistencia:AplicarMigracoesNaInicializacao", false))
        {
            return;
        }

        await using var escopo = app.Services.CreateAsyncScope();
        await escopo.ServiceProvider.GetRequiredService<BandeiraDbContext>().Database.MigrateAsync();
    }
}

/// <summary><c>/health</c>: o processo e o banco da bandeira de pé.</summary>
internal sealed class SaudeBanco(BandeiraDbContext contexto) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await contexto.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Banco da bandeira inacessível.");
}
