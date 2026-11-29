using Bank.Modulos.Transferencias.Application.Abstracoes;
using Bank.Modulos.Transferencias.Application.Observabilidade;
using Bank.Modulos.Transferencias.Application.Transferencias;
using Bank.Modulos.Transferencias.Endpoints;
using Bank.Modulos.Transferencias.Infrastructure.Persistencia;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Transferencias;

/// <summary>
/// Ponto de registro do módulo Transferências (specs/017-modulos-fundacao, contracts/formato-modulo.md 1.1.0;
/// specs/020-modulo-transferencias, research R9). Único tipo público fora do contrato.
/// </summary>
public static class ModuloTransferencias
{
    /// <summary>Nome do medidor das métricas de transferência, para a exportação da API (research R8).</summary>
    public const string NomeMedidor = "Bank.Transferencias";

    /// <summary>Registro comum à API e ao Worker: persistência, repositório, unidade de transferência e extrato.</summary>
    public static IServiceCollection AddModuloTransferencias(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddBancoCompartilhado(configuracao)
            .AddContextoDeDados<TransferenciasDbContext>(npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", TransferenciasDbContext.Schema));

        servicos.TryAddSingleton(TimeProvider.System);

        servicos.AddScoped<ITransferenciaRepositorio, TransferenciaRepositorio>();
        servicos.AddScoped<IUnidadeDeTransferencia, UnidadeDeTransferencia>();
        servicos.AddScoped<IExtratoConsultas, ConsultasExtrato>();

        return servicos;
    }

    /// <summary>
    /// Só na API: limites (validados na inicialização), calendário, métricas, casos de uso e as migrations do módulo,
    /// depois das do núcleo antigo, de Identidade e de Contas (research R9).
    /// </summary>
    public static IServiceCollection AddModuloTransferenciasApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        // Limites da PF (specs/009-limite-transferencia, FR-016): configuração inválida impede a API de subir.
        servicos.AddOptions<LimitesTransferenciaOptions>()
            .BindConfiguration(LimitesTransferenciaOptions.Secao)
            .ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<LimitesTransferenciaOptions>, ValidadorLimitesTransferenciaOptions>();

        servicos.TryAddSingleton<CalendarioBrasilia>();
        servicos.AddMetrics();
        servicos.AddSingleton<MetricasTransferencias>();

        servicos.AddScoped<RealizarTransferencia>();
        servicos.AddScoped<ConsultarDestinatario>();
        servicos.AddScoped<ObterExtrato>();
        servicos.AddScoped<ConsultarTransferencia>();
        servicos.AddScoped<ConsultarLimites>();

        servicos.AddOptions<PersistenciaTransferenciasOptions>().BindConfiguration(PersistenciaTransferenciasOptions.Secao);
        servicos.AddHostedService<MigracoesTransferenciasNaInicializacao>();

        return servicos;
    }

    /// <summary>Só no Worker: nada próprio (formato 1.1.0).</summary>
    public static IServiceCollection AddModuloTransferenciasWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>As cinco rotas de <c>/api/v1/transferencias</c> (research R7).</summary>
    public static IEndpointRouteBuilder MapModuloTransferencias(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        rotas.MapTransferenciasEndpoints();
        return rotas;
    }
}
