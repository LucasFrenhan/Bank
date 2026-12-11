using Bandeira.Api.Application.Estornos;
using Bandeira.Api.Application.Observabilidade;
using Microsoft.Extensions.Options;

namespace Bandeira.Api.Infrastructure.Estornos;

/// <summary>Seção <c>Bandeira:Estorno</c> (specs/027-pagamento-parcial-estorno, research R7; data-model §6).</summary>
internal sealed class EstornoOptions
{
    public const string Secao = "Bandeira:Estorno";

    public bool Habilitada { get; set; } = true;

    /// <summary>Pendentes mais antigos que isto são aprovados pela rotina (24 h; 1 min em desenvolvimento).</summary>
    public TimeSpan AprovacaoAutomaticaApos { get; set; } = TimeSpan.FromHours(24);

    public TimeSpan Intervalo { get; set; } = TimeSpan.FromSeconds(60);

    public int Lote { get; set; } = 100;
}

/// <summary>
/// Aprova os estornos pendentes há mais de <see cref="EstornoOptions.AprovacaoAutomaticaApos"/> a cada
/// <see cref="EstornoOptions.Intervalo"/> (como <c>ExpiracaoReservasHospedada</c>), repetindo enquanto o lote vier cheio.
/// </summary>
internal sealed partial class AprovacaoAutomaticaHospedada(
    IServiceScopeFactory escopos,
    IOptions<EstornoOptions> opcoes,
    ILogger<AprovacaoAutomaticaHospedada> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var configuracao = opcoes.Value;
        if (!configuracao.Habilitada)
        {
            return;
        }

        using var temporizador = new PeriodicTimer(configuracao.Intervalo);
        do
        {
            try
            {
                int aprovados;
                do
                {
                    using var atividade = MetricasBandeira.Fonte.StartActivity("bandeira.estornos.aprovacao-automatica");
                    await using var escopo = escopos.CreateAsyncScope();
                    aprovados = await escopo.ServiceProvider.GetRequiredService<DecidirEstorno>()
                        .AprovarPendentesAsync(configuracao.AprovacaoAutomaticaApos, configuracao.Lote, stoppingToken);
                    if (aprovados > 0)
                    {
                        LogAprovados(logger, aprovados);
                    }
                }
                while (aprovados == configuracao.Lote && !stoppingToken.IsCancellationRequested);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFalha(logger, ex);
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Quantidade} estornos pendentes aprovados automaticamente")]
    private static partial void LogAprovados(ILogger logger, int quantidade);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha na rodada de aprovação automática de estornos")]
    private static partial void LogFalha(ILogger logger, Exception ex);
}
