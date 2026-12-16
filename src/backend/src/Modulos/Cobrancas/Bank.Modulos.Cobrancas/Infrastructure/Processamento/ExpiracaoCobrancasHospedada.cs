using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel.Infrastructure.Hospedagem;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cobrancas.Infrastructure.Processamento;

/// <summary>
/// Chama <see cref="ExpirarCobrancas"/> na partida, à 00:00 de Brasília e a cada intervalo (specs/030-cobrancas-recebidas,
/// R8), separada da rotina de recebíveis, que só trabalha em dia útil. Uma falha é registrada e não encerra o serviço.
/// </summary>
internal sealed partial class ExpiracaoCobrancasHospedada(
    IServiceScopeFactory scopeFactory,
    IOptions<RotinaDiariaOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    ILogger<ExpiracaoCobrancasHospedada> logger) : RotinaDiariaHospedada(scopeFactory, opcoes, calendario, relogio)
{
    protected override Task ExecutarRodadaAsync(IServiceProvider servicos, CancellationToken cancellationToken) =>
        servicos.GetRequiredService<ExpirarCobrancas>().ExecutarAsync(cancellationToken);

    protected override void RegistrarFalha(Exception excecao) => LogFalha(logger, excecao);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao expirar cobranças; nova tentativa na próxima rodada")]
    private static partial void LogFalha(ILogger logger, Exception excecao);
}
