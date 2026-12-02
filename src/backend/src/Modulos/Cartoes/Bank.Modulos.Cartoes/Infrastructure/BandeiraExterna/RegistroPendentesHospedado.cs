using System.Diagnostics;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;

/// <summary>
/// Rotina do Worker que registra os cartões pendentes na bandeira (specs/025-bandeira-externa, R6; SC-005) a cada
/// <see cref="BandeiraOptions.IntervaloRegistroPendentes"/>, com um escopo e um span por rodada. Com a bandeira fora do
/// ar, o circuito faz a rodada terminar rápido.
/// </summary>
internal sealed partial class RegistroPendentesHospedado(
    IServiceScopeFactory escopos,
    IOptions<BandeiraOptions> opcoes,
    ILogger<RegistroPendentesHospedado> logger) : BackgroundService
{
    public const string NomeSpan = "registro de cartoes pendentes";

    private static readonly ActivitySource Fonte = new(ModuloCartoes.NomeFonteProcessamento);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var configuracao = opcoes.Value;
        using var temporizador = new PeriodicTimer(configuracao.IntervaloRegistroPendentes);
        do
        {
            try
            {
                using var atividade = Fonte.StartActivity(NomeSpan);
                await using var escopo = escopos.CreateAsyncScope();
                var resumo = await escopo.ServiceProvider.GetRequiredService<RegistrarCartoesPendentes>()
                    .ExecutarAsync(configuracao.LoteRegistroPendentes, stoppingToken);
                if (resumo.Ativados > 0 || resumo.Rejeitados > 0 || resumo.Interrompida)
                {
                    LogRodada(logger, resumo.Ativados, resumo.Rejeitados, resumo.Interrompida);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFalha(logger, ex);
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Registro de pendentes: {Ativados} ativado(s), {Rejeitados} rejeitado(s), interrompida pela bandeira: {Interrompida}")]
    private static partial void LogRodada(ILogger logger, int ativados, int rejeitados, bool interrompida);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha na rodada de registro de cartões pendentes; será tentado de novo na próxima")]
    private static partial void LogFalha(ILogger logger, Exception ex);
}
