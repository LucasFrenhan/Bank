using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.SharedKernel.Mensageria.Transporte;

/// <summary>
/// Consumidores de eventos do Worker (specs/024-remover-nucleo-antigo, research R4; contracts/assinatura-de-eventos.md):
/// um <see cref="ConsumidorEventos"/> por <see cref="AssinaturaDeEventos"/> declarada pelos módulos, cada um na sua
/// sessão. Na partida, verifica que assinaturas e manipuladores keyed formam pares, sem nome de consumidor nem fila
/// repetidos, antes de qualquer acesso ao broker.
/// </summary>
internal sealed class ConsumidoresDeEventos(
    IEnumerable<AssinaturaDeEventos> assinaturas,
    ServicosRegistrados servicosRegistrados,
    IServiceScopeFactory scopeFactory,
    ConexaoRabbitMq conexao,
    IOptions<MensageriaOptions> opcoes,
    TelemetriaMensageria telemetria,
    EstadoMensageria estado,
    TimeProvider relogio,
    ILogger<ConsumidoresDeEventos> logger) : BackgroundService
{
    private readonly AssinaturaDeEventos[] _assinaturas = [.. assinaturas];

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        Verificar(_assinaturas, servicosRegistrados.ChavesDe(typeof(IManipuladorDeEventos)));

        foreach (var assinatura in _assinaturas)
        {
            estado.Registrar(assinatura.NomeConsumidor);
        }

        return base.StartAsync(cancellationToken);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(_assinaturas.Select(assinatura =>
            new ConsumidorEventos(assinatura, _assinaturas, scopeFactory, conexao, opcoes, telemetria, estado, relogio, logger)
                .ExecutarAsync(stoppingToken)));

    /// <summary>Pares assinatura ↔ manipulador keyed, sem repetição (contracts/assinatura-de-eventos.md).</summary>
    private static void Verificar(IReadOnlyList<AssinaturaDeEventos> assinaturas, IReadOnlyList<string> manipuladores)
    {
        foreach (var grupo in assinaturas.GroupBy(a => a.NomeConsumidor, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            throw new InvalidOperationException(
                $"O consumidor '{grupo.Key}' tem mais de uma {nameof(AssinaturaDeEventos)} registrada.");
        }

        foreach (var grupo in assinaturas.GroupBy(a => a.Fila, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            throw new InvalidOperationException(
                $"A fila '{grupo.Key}' é consumida por mais de uma {nameof(AssinaturaDeEventos)}: " +
                string.Join(", ", grupo.Select(a => $"'{a.NomeConsumidor}'")) + ".");
        }

        foreach (var assinatura in assinaturas.Where(a => !manipuladores.Contains(a.NomeConsumidor, StringComparer.Ordinal)))
        {
            throw new InvalidOperationException(
                $"Nenhum {nameof(IManipuladorDeEventos)} registrado para o consumidor '{assinatura.NomeConsumidor}'.");
        }

        foreach (var nome in manipuladores.Where(m => !assinaturas.Any(a => string.Equals(a.NomeConsumidor, m, StringComparison.Ordinal))))
        {
            throw new InvalidOperationException(
                $"O {nameof(IManipuladorDeEventos)} do consumidor '{nome}' não tem {nameof(AssinaturaDeEventos)}; registre-o com AddEntradaDeEventos.");
        }
    }
}
