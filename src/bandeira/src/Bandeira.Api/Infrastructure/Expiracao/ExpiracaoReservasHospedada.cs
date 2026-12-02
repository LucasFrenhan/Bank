using Bandeira.Api.Application.Autorizacoes;
using Bandeira.Api.Application.Observabilidade;
using Microsoft.Extensions.Options;

namespace Bandeira.Api.Infrastructure.Expiracao;

/// <summary>Seção <c>Bandeira:Expiracao</c> (data-model §2, "Rotina de expiração").</summary>
internal sealed class ExpiracaoOptions
{
    public const string Secao = "Bandeira:Expiracao";

    public bool Habilitada { get; set; } = true;

    public TimeSpan Intervalo { get; set; } = TimeSpan.FromSeconds(60);

    public int Lote { get; set; } = 100;
}

/// <summary>
/// Desfaz as reservas não confirmadas a cada <see cref="ExpiracaoOptions.Intervalo"/>: 14 min de
/// reserva + 60 s da rotina = limite de volta em até 15 min (SC-006). Repete enquanto o lote vier cheio.
/// </summary>
internal sealed partial class ExpiracaoReservasHospedada(
    IServiceScopeFactory escopos,
    IOptions<ExpiracaoOptions> opcoes,
    ILogger<ExpiracaoReservasHospedada> logger) : BackgroundService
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
                int desfeitas;
                do
                {
                    using var atividade = MetricasBandeira.Fonte.StartActivity("bandeira.expiracao");
                    await using var escopo = escopos.CreateAsyncScope();
                    desfeitas = await escopo.ServiceProvider.GetRequiredService<ExpirarReservas>().ExecutarAsync(configuracao.Lote, stoppingToken);
                    if (desfeitas > 0)
                    {
                        LogDesfeitas(logger, desfeitas);
                    }
                }
                while (desfeitas == configuracao.Lote && !stoppingToken.IsCancellationRequested);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFalha(logger, ex);
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Quantidade} reservas vencidas desfeitas")]
    private static partial void LogDesfeitas(ILogger logger, int quantidade);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha na rodada de expiração de reservas")]
    private static partial void LogFalha(ILogger logger, Exception ex);
}
