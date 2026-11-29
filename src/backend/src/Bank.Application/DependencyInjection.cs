using Bank.Application.Abstracoes;
using Bank.Application.Cartoes;
using Bank.Application.Cobrancas;
using Bank.Application.Faturas;
using Bank.Application.Notificacoes;
using Bank.Application.Observabilidade;
using Bank.Application.Processamento;
using Bank.Application.Recebiveis;
using Bank.Application.Usuarios;
using Bank.Modulos.Cartoes.Contratos;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bank.Application;

/// <summary>Registro dos serviços da camada de aplicação.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<CartoesOptions>()
            .BindConfiguration(CartoesOptions.Secao)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<CartoesOptions>, ValidadorCartoesOptions>();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<CalendarioBrasilia>();
        services.AddSingleton<MetricasCartoes>();
        services.AddSingleton<MetricasCobrancas>(); // specs/021-modulo-cartoes, research R11

        services.AddScoped<RegistrarUsuario>();

        // Cartão de crédito (specs/014-cartao-credito-cobrancas)
        services.AddScoped<SolicitarCartao>();
        services.AddScoped<ObterMeuCartao>();
        services.AddScoped<ExibirDadosCartao>();
        services.AddScoped<EmitirCobranca>();
        services.AddScoped<ConsultarCobranca>();
        services.AddScoped<ConsultarCobrancaPorCodigo>();
        services.AddScoped<ListarMinhasCobrancas>();
        services.AddScoped<CancelarCobranca>();
        services.AddScoped<PagarCobranca>();
        // Contrato de Cartões, ainda implementado no núcleo antigo (specs/021-modulo-cartoes, research R4 a R8).
        services.AddScoped<IPagamentosCartoes, PagamentosCartoes>();
        services.AddSingleton<IConsultasCartoes, ConsultasCartoes>();
        services.AddScoped<ListarFaturas>();
        services.AddScoped<ObterFatura>();
        services.AddScoped<PagarFatura>();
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

        // Rotina de Cartões, separada da de recebíveis (specs/021-modulo-cartoes, research R9).
        services.AddSingleton<MetricasProcessamentoCartoes>();
        services.AddScoped<ProcessarCartoesDoDia>();

        return services;
    }
}
