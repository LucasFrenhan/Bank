using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Notificacoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Infrastructure.Mensageria;
using Bank.Modulos.Notificacoes.Infrastructure.Persistencia;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Infrastructure.Mensageria;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bank.Modulos.Notificacoes;

/// <summary>
/// Ponto de registro do módulo Notificações (specs/017-modulos-fundacao, contracts/formato-modulo.md 1.1.0;
/// specs/023-modulo-notificacoes, research R10). Único tipo público fora do contrato. Sem rotas (FR-002).
/// </summary>
public static class ModuloNotificacoes
{
    /// <summary>Medidor das métricas de notificações (instrumento <c>bank.notificacoes.enviadas</c>), para a exportação do Worker.</summary>
    public const string NomeMedidor = "Bank.Notificacoes";

    /// <summary>Registro comum à API e ao Worker: persistência e repositório de Notificações.</summary>
    public static IServiceCollection AddModuloNotificacoes(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddBancoCompartilhado(configuracao)
            .AddContextoDeDados<NotificacoesDbContext>(npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", NotificacoesDbContext.Schema));

        servicos.AddScoped<INotificacoesAuditoria, NotificacoesAuditoriaRepositorio>();

        return servicos;
    }

    /// <summary>Só na API: as migrations do módulo, depois das do núcleo antigo e dos outros módulos (research R10).</summary>
    public static IServiceCollection AddModuloNotificacoesApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddOptions<PersistenciaNotificacoesOptions>().BindConfiguration(PersistenciaNotificacoesOptions.Secao);
        servicos.AddHostedService<MigracoesNotificacoesNaInicializacao>();

        return servicos;
    }

    /// <summary>
    /// Só no Worker: métricas, casos de uso e os manipuladores keyed pelo nome do consumidor
    /// (specs/023-modulo-notificacoes, research R3 e R10).
    /// </summary>
    public static IServiceCollection AddModuloNotificacoesWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.TryAddSingleton(TimeProvider.System);
        servicos.AddMetrics();
        servicos.AddSingleton<MetricasNotificacoes>();
        servicos.AddScoped<INotificadorTransferencia, NotificarTransferenciaConcluida>();
        servicos.AddScoped<INotificadorCobranca, NotificarCobrancaPaga>();

        servicos.AddEntradaDeEventos<ManipuladorTransferenciaConcluida>(AssinaturasNotificacoes.Transferencias);
        servicos.AddEntradaDeEventos<ManipuladorCobrancaPaga>(AssinaturasNotificacoes.Cobrancas);

        return servicos;
    }
}
