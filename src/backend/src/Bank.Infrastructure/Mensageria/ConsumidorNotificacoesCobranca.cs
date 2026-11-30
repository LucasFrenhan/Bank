using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Infrastructure.Mensageria;

/// <summary>
/// Consumidor <c>notificacoes-cobrancas</c> da fila <c>notificacoes.cobrancas.fila</c>
/// (specs/014-cartao-credito-cobrancas, US7). Leitura e efeito ficam com o manipulador registrado para o nome do
/// consumidor (specs/023-modulo-notificacoes, research R4).
/// </summary>
internal sealed class ConsumidorNotificacoesCobranca(
    IServiceScopeFactory scopeFactory,
    IServiceProviderIsKeyedService servicosRegistrados,
    ConexaoRabbitMq conexao,
    IOptions<MensageriaOptions> opcoes,
    TelemetriaMensageria telemetria,
    EstadoMensageria estado,
    TimeProvider relogio,
    ILogger<ConsumidorNotificacoesCobranca> logger)
    : ConsumidorEventos(scopeFactory, servicosRegistrados, conexao, opcoes, telemetria, estado, relogio, logger)
{
    protected override DescritorFila Fila => TopologiaMensageria.Cobrancas;
}
