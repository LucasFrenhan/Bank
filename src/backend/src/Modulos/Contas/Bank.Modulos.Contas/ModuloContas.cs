using Bank.Modulos.Contas.Application.Abertura;
using Bank.Modulos.Contas.Application.Abstracoes;
using Bank.Modulos.Contas.Application.Carteiras;
using Bank.Modulos.Contas.Application.Movimentacoes;
using Bank.Modulos.Contas.Application.Observabilidade;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Endpoints;
using Bank.Modulos.Contas.Infrastructure.Identidade;
using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Infrastructure.Persistencia.Migrations;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Contas;

/// <summary>
/// Ponto de registro do módulo Contas (specs/017-modulos-fundacao, contracts/formato-modulo.md 1.1.0;
/// specs/019-modulo-contas, research R12). Único tipo público fora do contrato.
/// </summary>
public static class ModuloContas
{
    /// <summary>Medidor do módulo (specs/027-pagamento-parcial-estorno, R10), registrado pela API e pelo Worker.</summary>
    public const string NomeMedidor = MetricasContas.NomeMeter;

    /// <summary>Registro comum à API e ao Worker: persistência, consultas, movimentação e abertura de conta.</summary>
    public static IServiceCollection AddModuloContas(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddBancoCompartilhado(configuracao)
            .AddContextoDeDados<ContasDbContext>(npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ContasDbContext.Schema));

        // Saldo de demonstração por perfil, zero em Production (spec 003, FR-013; research R7 e R12).
        servicos.AddOptions<SaldoInicialOptions>().BindConfiguration(SaldoInicialOptions.Secao).ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<SaldoInicialOptions>>(sp =>
            new ValidadorSaldoInicialOptions(sp.GetRequiredService<IHostEnvironment>().IsProduction()));

        servicos.TryAddSingleton(TimeProvider.System);

        servicos.AddSingleton<MetricasContas>();
        servicos.AddScoped<ICarteiraRepositorio, CarteiraRepositorio>();
        servicos.AddScoped<IGeradorNumeroConta, GeradorNumeroConta>();
        servicos.AddScoped<IConsultasContas, ConsultasContas>();
        servicos.AddScoped<IMovimentacaoContas, MovimentacaoContas>();
        servicos.AddScoped<IAberturaContas, AberturaContas>();

        return servicos;
    }

    /// <summary>
    /// Só na API: carteira do titular, a porta de Identidade para a claim <c>carteira_id</c>, a inscrição do contexto
    /// no coordenador de migrations e as aberturas pendentes, que partem depois dele (specs/024-remover-nucleo-antigo, R8).
    /// </summary>
    public static IServiceCollection AddModuloContasApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddScoped<ObterMinhaCarteira>();
        servicos.AddScoped<ICarteiraDoTitular, CarteiraDoTitular>();

        servicos.AddMigracoesNaInicializacao<ContasDbContext>(HistoricoDaMain.Ids);
        servicos.AddOptions<PersistenciaContasOptions>().BindConfiguration(PersistenciaContasOptions.Secao);
        servicos.AddHostedService<LancamentosDeAberturaNaInicializacao>();

        return servicos;
    }

    /// <summary>Só no Worker: nada próprio por enquanto (formato 1.1.0); a liquidação usa o registro comum.</summary>
    public static IServiceCollection AddModuloContasWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Endpoint da carteira do titular.</summary>
    public static IEndpointRouteBuilder MapModuloContas(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        rotas.MapCarteiras();
        return rotas;
    }
}
