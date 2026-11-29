using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.SharedKernel.Infrastructure.Hospedagem;

/// <summary>
/// Agendamento das rotinas do processamento diário no Worker (specs/014-cartao-credito-cobrancas, research R7;
/// specs/021-modulo-cartoes, research R10). Uma só seção, lida por todas as rotinas.
/// </summary>
public sealed class RotinaDiariaOptions
{
    public const string Secao = "ProcessamentoDiario";

    public bool Habilitado { get; set; } = true;

    /// <summary>Intervalo entre verificações; a 00:00 de Brasília sempre dispara uma.</summary>
    public int IntervaloSegundos { get; set; } = 60;
}

internal sealed class ValidadorRotinaDiariaOptions : IValidateOptions<RotinaDiariaOptions>
{
    public ValidateOptionsResult Validate(string? name, RotinaDiariaOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return options.IntervaloSegundos < 1
            ? ValidateOptionsResult.Fail($"{RotinaDiariaOptions.Secao}:{nameof(RotinaDiariaOptions.IntervaloSegundos)} deve ser de pelo menos 1 segundo.")
            : ValidateOptionsResult.Success;
    }
}

/// <summary>
/// Base das rotinas diárias hospedadas (specs/021-modulo-cartoes, research R10): executa uma rodada na partida, à
/// 00:00 de Brasília e a cada intervalo, num escopo próprio. Uma falha na rodada é registrada pela rotina e não
/// encerra o serviço. Cada rotina é um serviço hospedado separado, então uma não espera nem depende da outra.
/// </summary>
public abstract class RotinaDiariaHospedada(
    IServiceScopeFactory scopeFactory,
    IOptions<RotinaDiariaOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opcoes.Value.Habilitado)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var escopo = scopeFactory.CreateAsyncScope();
                await ExecutarRodadaAsync(escopo.ServiceProvider, stoppingToken);
            }
            catch (Exception excecao) when (!stoppingToken.IsCancellationRequested)
            {
                RegistrarFalha(excecao);
            }

            await Task.Delay(EsperaAteAProximaRodada(relogio.GetUtcNow()), stoppingToken);
        }
    }

    /// <summary>Uma rodada da rotina, com os serviços do escopo criado para ela.</summary>
    protected abstract Task ExecutarRodadaAsync(IServiceProvider servicos, CancellationToken cancellationToken);

    /// <summary>Registra a falha de uma rodada; a próxima acontece normalmente.</summary>
    protected abstract void RegistrarFalha(Exception excecao);

    /// <summary>O intervalo configurado ou, se for antes, até a próxima 00:00 de Brasília.</summary>
    internal TimeSpan EsperaAteAProximaRodada(DateTimeOffset agora)
    {
        var intervalo = TimeSpan.FromSeconds(opcoes.Value.IntervaloSegundos);
        var ateAMeiaNoite = calendario.Hoje(agora).FimUtc - agora;
        return ateAMeiaNoite < intervalo ? ateAMeiaNoite : intervalo;
    }
}

/// <summary>Registro das rotinas diárias (specs/021-modulo-cartoes, research R10).</summary>
public static class ExtensoesRotinaDiaria
{
    /// <summary>
    /// Registra a rotina como serviço hospedado e, uma única vez, a seção <see cref="RotinaDiariaOptions.Secao"/>,
    /// validada na partida, o calendário de Brasília e o relógio.
    /// </summary>
    public static IServiceCollection AddRotinaDiaria<TRotina>(this IServiceCollection servicos)
        where TRotina : RotinaDiariaHospedada
    {
        ArgumentNullException.ThrowIfNull(servicos);

        if (!servicos.Any(d => d.ServiceType == typeof(IValidateOptions<RotinaDiariaOptions>)))
        {
            servicos.AddOptions<RotinaDiariaOptions>().BindConfiguration(RotinaDiariaOptions.Secao).ValidateOnStart();
            servicos.AddSingleton<IValidateOptions<RotinaDiariaOptions>, ValidadorRotinaDiariaOptions>();
        }

        servicos.TryAddSingleton(TimeProvider.System);
        servicos.TryAddSingleton<CalendarioBrasilia>();
        servicos.AddHostedService<TRotina>();

        return servicos;
    }
}
