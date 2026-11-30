using Bank.Application.Abstracoes;
using Bank.Infrastructure.Mensageria;
using Bank.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bank.Infrastructure;

/// <summary>Registro dos serviços de infraestrutura (persistência, segurança, mensageria).</summary>
public static class DependencyInjection
{
    /// <summary>Tudo o que a API usa: persistência, serviços de inicialização do banco e segurança.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddPersistencia(configuration);

        // Só a API aplica migrations (specs/010-mensageria-rabbitmq, R9). Os módulos registram as deles depois (research R12).
        services.AddHostedService<MigracoesNaInicializacao>();

        return services;
    }

    /// <summary>Persistência compartilhada pela API e pelo Worker (research R7; spec 010, R9).</summary>
    public static IServiceCollection AddPersistencia(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<PersistenciaOptions>().BindConfiguration(PersistenciaOptions.Secao);
        // Conexão do escopo compartilhada com os contextos dos módulos (specs/018-modulo-identidade, research R2).
        services.AddBancoCompartilhado(configuration).AddContextoDeDados<BankDbContext>();
        services.TryAddSingleton(TimeProvider.System);
        // Gravação no outbox para os módulos, na transação compartilhada (specs/020-modulo-transferencias, research R4).
        services.AddScoped<ISaidaDeEventos, SaidaDeEventosOutbox>();
        services.AddScoped<INotificacoesAuditoria, NotificacoesAuditoriaRepositorio>(); // spec 011, R2

        return services;
    }

    /// <summary>
    /// Mensageria do Worker: conexão, topologia, despachante do outbox e consumidores
    /// (specs/010-mensageria-rabbitmq, research R1, R3–R7).
    /// </summary>
    public static IServiceCollection AddMensageria(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<MensageriaOptions>().BindConfiguration(MensageriaOptions.Secao).ValidateOnStart();
        services.AddSingleton<IValidateOptions<MensageriaOptions>, ValidadorMensageriaOptions>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddMetrics();
        services.AddSingleton<TelemetriaMensageria>();
        services.AddSingleton<ConexaoRabbitMq>();
        services.AddSingleton<EstadoMensageria>();
        services.AddHostedService<TopologiaNaInicializacao>();
        services.AddHostedService<DespachanteOutbox>();
        services.AddHostedService<ConsumidorNotificacoesTransferencia>();
        services.AddHostedService<ConsumidorNotificacoesCobranca>(); // spec 014, US7
        // Manipuladores keyed pelo nome do consumidor (specs/023-modulo-notificacoes, research R4).
        services.AddKeyedScoped<IManipuladorDeEventos, ManipuladorTransferenciaConcluida>(NomesConsumidores.Transferencias);
        services.AddKeyedScoped<IManipuladorDeEventos, ManipuladorCobrancaPaga>(NomesConsumidores.Cobrancas);

        return services;
    }
}
