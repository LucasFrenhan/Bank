using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Infrastructure.Mensageria;

/// <summary>
/// Consumidor <c>notificacoes-transferencias</c> da fila <c>notificacoes.transferencias.fila</c>
/// (specs/010-mensageria-rabbitmq, US1, FR-016). Leitura e efeito ficam com o manipulador registrado para o nome do
/// consumidor (specs/023-modulo-notificacoes, research R4).
/// </summary>
internal sealed class ConsumidorNotificacoesTransferencia(
    IServiceScopeFactory scopeFactory,
    IServiceProviderIsKeyedService servicosRegistrados,
    ConexaoRabbitMq conexao,
    IOptions<MensageriaOptions> opcoes,
    TelemetriaMensageria telemetria,
    EstadoMensageria estado,
    TimeProvider relogio,
    ILogger<ConsumidorNotificacoesTransferencia> logger)
    : ConsumidorEventos(scopeFactory, servicosRegistrados, conexao, opcoes, telemetria, estado, relogio, logger)
{
    protected override DescritorFila Fila => TopologiaMensageria.Transferencias;
}
