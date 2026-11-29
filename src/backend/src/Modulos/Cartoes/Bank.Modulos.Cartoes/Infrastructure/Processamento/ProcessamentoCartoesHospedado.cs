using Bank.Modulos.Cartoes.Application.Processamento;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel.Infrastructure.Hospedagem;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Infrastructure.Processamento;

/// <summary>
/// Chama <see cref="ProcessarCartoesDoDia"/> (lançamento de compras e liberação de faturas) na partida, à 00:00 de
/// Brasília e a cada intervalo (specs/021-modulo-cartoes, FR-014a; research R9, R10). Serviço hospedado próprio: uma
/// falha ou demora aqui não afeta a rotina de recebíveis.
/// </summary>
internal sealed partial class ProcessamentoCartoesHospedado(
    IServiceScopeFactory scopeFactory,
    IOptions<RotinaDiariaOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    ILogger<ProcessamentoCartoesHospedado> logger) : RotinaDiariaHospedada(scopeFactory, opcoes, calendario, relogio)
{
    protected override Task ExecutarRodadaAsync(IServiceProvider servicos, CancellationToken cancellationToken) =>
        servicos.GetRequiredService<ProcessarCartoesDoDia>().ExecutarAsync(cancellationToken);

    protected override void RegistrarFalha(Exception excecao) => LogFalha(logger, excecao);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao executar o processamento diário; nova tentativa na próxima rodada")]
    private static partial void LogFalha(ILogger logger, Exception excecao);
}
