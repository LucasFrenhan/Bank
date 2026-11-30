using Bank.Application.Abstracoes;
using Bank.Application.Notificacoes;
using Bank.Application.Observabilidade;
using Bank.Application.Usuarios;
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

        services.AddScoped<RegistrarUsuario>();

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
}
