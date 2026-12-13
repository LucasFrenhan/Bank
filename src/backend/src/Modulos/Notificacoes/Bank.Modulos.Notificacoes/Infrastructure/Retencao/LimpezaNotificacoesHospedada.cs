using Bank.Modulos.Notificacoes.Application.Retencao;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Notificacoes.Infrastructure.Retencao;

/// <summary>
/// Agendamento da retenção no Worker (specs/028-notificacoes-clientes, FR-022; research R11), no molde de
/// <c>LimpezaSessoesHospedado</c> de Identidade: chama <see cref="LimpezaNotificacoes"/> na partida e a cada
/// <see cref="NotificacoesOptions.IntervaloLimpeza"/>; uma falha é registrada e não encerra o serviço.
/// </summary>
internal sealed partial class LimpezaNotificacoesHospedada(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificacoesOptions> opcoes,
    ILogger<LimpezaNotificacoesHospedada> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var escopo = scopeFactory.CreateAsyncScope();
                await escopo.ServiceProvider.GetRequiredService<LimpezaNotificacoes>().ExecutarAsync(stoppingToken);
            }
            catch (Exception excecao) when (!stoppingToken.IsCancellationRequested)
            {
                LogFalha(logger, excecao);
            }

            await Task.Delay(opcoes.Value.IntervaloLimpeza, stoppingToken);
        }
    }

    [LoggerMessage(EventId = 5124, Level = LogLevel.Error, Message = "Falha na retenção das notificações ao cliente; nova tentativa na próxima rodada")]
    private static partial void LogFalha(ILogger logger, Exception excecao);
}
