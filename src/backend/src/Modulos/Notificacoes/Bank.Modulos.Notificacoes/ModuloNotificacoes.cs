using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Caixa;
using Bank.Modulos.Notificacoes.Application.Notificacoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Endpoints;
using Bank.Modulos.Notificacoes.Infrastructure.Mensageria;
using Bank.Modulos.Notificacoes.Infrastructure.Persistencia;
using Bank.Modulos.Notificacoes.Infrastructure.Persistencia.Migrations;
using Bank.Modulos.Notificacoes.Infrastructure.Retencao;
using Bank.Modulos.Notificacoes.Application.Retencao;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Infrastructure.Mensageria;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Notificacoes;

/// <summary>
/// Ponto de registro do módulo Notificações (specs/017-modulos-fundacao, contracts/formato-modulo.md 1.1.0;
/// specs/023-modulo-notificacoes, research R10). Único tipo público fora do contrato. As rotas da caixa de notificações
/// chegaram com a specs/028-notificacoes-clientes (research R9).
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
        servicos.AddScoped<INotificacoesCliente, NotificacoesClienteRepositorio>();

        servicos.AddOptions<NotificacoesOptions>().BindConfiguration(NotificacoesOptions.Secao).ValidateOnStart();
        servicos.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NotificacoesOptions>, ValidadorNotificacoesOptions>());

        return servicos;
    }

    /// <summary>
    /// Só na API: os casos de uso da caixa de notificações (specs/028-notificacoes-clientes) e a inscrição do contexto no
    /// coordenador de migrations (specs/024-remover-nucleo-antigo, R8).
    /// </summary>
    public static IServiceCollection AddModuloNotificacoesApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.TryAddSingleton(TimeProvider.System);
        servicos.AddScoped<ICaixaNotificacoes, CaixaNotificacoesConsultas>();
        servicos.AddScoped<LocalizacaoRecursos>(); // faturas localizadas pelo contrato de Cartões 1.4.0 (spec 029)
        servicos.AddScoped<ListarNotificacoes>();
        servicos.AddScoped<ContarNaoLidas>();
        servicos.AddScoped<MarcarLida>();
        servicos.AddScoped<MarcarTodasLidas>();

        servicos.AddMigracoesNaInicializacao<NotificacoesDbContext>(HistoricoDaMain.Ids);

        return servicos;
    }

    /// <summary>
    /// Só no Worker: métricas, casos de uso, os manipuladores keyed pelo nome do consumidor
    /// (specs/023-modulo-notificacoes, research R3 e R10) e a retenção (specs/028-notificacoes-clientes, R11).
    /// </summary>
    public static IServiceCollection AddModuloNotificacoesWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.TryAddSingleton(TimeProvider.System);
        servicos.AddMetrics();
        servicos.AddSingleton<MetricasNotificacoes>();
        servicos.AddScoped<NotificacoesAoCliente>();
        servicos.AddScoped<INotificadorTransferencia, NotificarTransferenciaConcluida>();
        servicos.AddScoped<INotificadorCobranca, NotificarCobrancaPaga>();
        servicos.AddScoped<INotificadorFaturaLiberada, NotificarFaturaLiberada>();
        servicos.AddScoped<INotificadorLembreteVencimento, NotificarFaturaAVencer>();
        servicos.AddScoped<INotificadorCobrancaEmitida, NotificarCobrancaEmitida>();
        servicos.AddScoped<INotificadorCobrancaRecusada, NotificarCobrancaRecusada>();
        servicos.AddScoped<INotificadorCobrancaExpirada, NotificarCobrancaExpirada>();
        servicos.AddScoped<INotificadorCobrancaCancelada, NotificarCobrancaCancelada>();

        servicos.AddEntradaDeEventos<ManipuladorTransferenciaConcluida>(AssinaturasNotificacoes.Transferencias);
        servicos.AddEntradaDeEventos<ManipuladorCobrancaPaga>(AssinaturasNotificacoes.Cobrancas);
        servicos.AddEntradaDeEventos<ManipuladorFaturaLiberada>(AssinaturasNotificacoes.FaturasLiberadas);
        servicos.AddEntradaDeEventos<ManipuladorLembreteVencimento>(AssinaturasNotificacoes.LembretesVencimento);
        servicos.AddEntradaDeEventos<ManipuladorCobrancaEmitida>(AssinaturasNotificacoes.CobrancasEmitidas);
        servicos.AddEntradaDeEventos<ManipuladorCobrancaRecusada>(AssinaturasNotificacoes.CobrancasRecusadas);
        servicos.AddEntradaDeEventos<ManipuladorCobrancaExpirada>(AssinaturasNotificacoes.CobrancasExpiradas);
        servicos.AddEntradaDeEventos<ManipuladorCobrancaCancelada>(AssinaturasNotificacoes.CobrancasCanceladas);

        // Retenção da caixa de notificações (specs/028-notificacoes-clientes, FR-022; research R11).
        servicos.AddScoped<LimpezaNotificacoes>();
        servicos.AddHostedService<LimpezaNotificacoesHospedada>();

        return servicos;
    }

    /// <summary>As rotas de <c>/api/v1/notificacoes</c> (specs/028-notificacoes-clientes, research R9).</summary>
    public static IEndpointRouteBuilder MapModuloNotificacoes(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        rotas.MapNotificacoesEndpoints();
        return rotas;
    }
}
