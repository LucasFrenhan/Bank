using Bank.Application.Processamento;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel.Infrastructure.Hospedagem;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Infrastructure.Processamento;

/// <summary>
/// Chama <see cref="ProcessarDia"/> (recebíveis) na partida, à 00:00 de Brasília e a cada intervalo
/// (specs/014-cartao-credito-cobrancas, FR-022; research R7; specs/021-modulo-cartoes, research R10). Uma falha é
/// registrada e não encerra o serviço.
/// </summary>
internal sealed partial class ProcessamentoDiarioHospedado(
    IServiceScopeFactory scopeFactory,
    IOptions<RotinaDiariaOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    ILogger<ProcessamentoDiarioHospedado> logger) : RotinaDiariaHospedada(scopeFactory, opcoes, calendario, relogio)
{
    protected override Task ExecutarRodadaAsync(IServiceProvider servicos, CancellationToken cancellationToken) =>
        servicos.GetRequiredService<ProcessarDia>().ExecutarAsync(cancellationToken);

    protected override void RegistrarFalha(Exception excecao) => LogFalha(logger, excecao);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao executar o processamento diário; nova tentativa na próxima rodada")]
    private static partial void LogFalha(ILogger logger, Exception excecao);
}
