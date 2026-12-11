using System.Diagnostics;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Estornos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Infrastructure.Processamento;

/// <summary>
/// Rotina do Worker que expira os estornos sem decisão da bandeira (specs/027-pagamento-parcial-estorno, R7) a cada
/// <see cref="EstornoCartoesOptions.IntervaloExpiracao"/>, com um span por rodada e um escopo por estorno.
/// </summary>
internal sealed partial class ExpiracaoEstornosHospedada(
    IServiceScopeFactory escopos,
    IOptions<CartoesOptions> opcoes,
    ILogger<ExpiracaoEstornosHospedada> logger) : BackgroundService
{
    public const string NomeSpan = "expiracao de estornos";

    private static readonly ActivitySource Fonte = new(ModuloCartoes.NomeFonteProcessamento);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var configuracao = opcoes.Value.Estorno;
        if (!configuracao.Habilitado)
        {
            return;
        }

        using var temporizador = new PeriodicTimer(configuracao.IntervaloExpiracao);
        do
        {
            try
            {
                await RodadaAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFalha(logger, ex);
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task RodadaAsync(CancellationToken cancellationToken)
    {
        using var atividade = Fonte.StartActivity(NomeSpan);
        IReadOnlyList<Domain.EstornoId> vencidos;
        await using (var escopo = escopos.CreateAsyncScope())
        {
            vencidos = await escopo.ServiceProvider.GetRequiredService<ExpirarEstornos>().ListarAsync(cancellationToken);
        }

        var expirados = 0;
        foreach (var estornoId in vencidos)
        {
            try
            {
                await using var escopo = escopos.CreateAsyncScope();
                if (await escopo.ServiceProvider.GetRequiredService<ExpirarEstornos>().ExpirarAsync(estornoId, cancellationToken))
                {
                    expirados++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFalhaNoEstorno(logger, ex, estornoId.Valor);
            }
        }

        atividade?.SetTag("expirados", expirados);
        if (expirados > 0)
        {
            LogRodada(logger, expirados);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Expiração de estornos: {Expirados} expirado(s)")]
    private static partial void LogRodada(ILogger logger, int expirados);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao expirar o estorno {EstornoId}; será tentado de novo na próxima rodada")]
    private static partial void LogFalhaNoEstorno(ILogger logger, Exception ex, Guid estornoId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha na rodada de expiração de estornos; será tentada de novo na próxima")]
    private static partial void LogFalha(ILogger logger, Exception ex);
}
