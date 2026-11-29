using Bank.Application.Abstracoes;
using Bank.Application.Cobrancas;
using Bank.Application.Notificacoes;
using Bank.Application.Observabilidade;
using Bank.Application.Processamento;
using Bank.Application.Recebiveis;
using Bank.Application.Usuarios;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bank.Application;

/// <summary>Registro dos serviços da camada de aplicação.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<CalendarioBrasilia>();
        services.AddSingleton<MetricasCobrancas>(); // specs/021-modulo-cartoes, research R11

        services.AddScoped<RegistrarUsuario>();

        // Cobranças e recebíveis (specs/014-cartao-credito-cobrancas); Cartões é módulo (specs/021-modulo-cartoes)
        services.AddScoped<EmitirCobranca>();
        services.AddScoped<ConsultarCobranca>();
        services.AddScoped<ConsultarCobrancaPorCodigo>();
        services.AddScoped<ListarMinhasCobrancas>();
        services.AddScoped<CancelarCobranca>();
        services.AddScoped<PagarCobranca>();
        services.AddScoped<ListarRecebiveis>();
        services.AddScoped<ObterRecebivel>();
        services.AddScoped<AnteciparRecebivel>();

        return services;
    }

    /// <summary>
    /// Casos de uso do Worker (specs/010-mensageria-rabbitmq, research R8): só as notificações. O
    /// Worker não registra <see cref="AddApplication"/>, cujos casos de uso dependem de serviços
    /// que só a API tem.
    /// </summary>
    public static IServiceCollection AddNotificacoes(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<MetricasNotificacoes>();
        services.AddScoped<INotificadorTransferencia, NotificarTransferenciaConcluida>();
        services.AddScoped<INotificadorCobranca, NotificarCobrancaPaga>();

        return services;
    }

    /// <summary>Processamento diário, hospedado pelo Worker (specs/014-cartao-credito-cobrancas, research R7).</summary>
    public static IServiceCollection AddProcessamento(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<CalendarioBrasilia>();
        services.AddSingleton<MetricasProcessamento>();
        services.AddScoped<ProcessarDia>();

        return services;
    }
}
