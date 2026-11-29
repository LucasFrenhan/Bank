using Bank.Application.Abstracoes;
using Bank.Infrastructure.Mensageria;
using Bank.Infrastructure.Persistencia;
using Bank.Infrastructure.Processamento;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Infrastructure.Hospedagem;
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

        // Cobranças e recebíveis (specs/014-cartao-credito-cobrancas, research R9)
        services.AddScoped<IUnidadeDeTrabalhoNucleo, UnidadeDeTrabalho>();
        services.AddScoped<ICobrancaRepositorio, CobrancaRepositorio>();
        services.AddScoped<ICobrancaConsultas, CobrancaConsultas>();
        services.AddScoped<IRecebivelRepositorio, RecebivelRepositorio>();
        services.AddScoped<IRecebivelConsultas, RecebivelConsultas>();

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

        return services;
    }

    /// <summary>
    /// Agendamento do processamento diário no Worker (specs/014-cartao-credito-cobrancas, research R7): a rotina de
    /// recebíveis; a de Cartões é registrada pelo módulo, sobre a mesma seção (specs/021-modulo-cartoes, research R9, R10).
    /// </summary>
    public static IServiceCollection AddProcessamentoDiario(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddRotinaDiaria<ProcessamentoDiarioHospedado>();

        return services;
    }
}
