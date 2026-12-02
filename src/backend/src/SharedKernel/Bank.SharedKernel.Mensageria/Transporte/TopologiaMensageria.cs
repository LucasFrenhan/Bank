using Bank.SharedKernel.Aplicacao;
using RabbitMQ.Client;

namespace Bank.SharedKernel.Mensageria.Transporte;

/// <summary>
/// Exchanges, filas e bindings (specs/010-mensageria-rabbitmq, FR-006, research R5;
/// contracts/topologia-e-mensagens.md), todos duráveis e declarados de forma idempotente. O
/// despachante e os consumidores usam a mesma função, então as declarações nunca divergem. As filas vêm das
/// assinaturas declaradas pelos módulos; DLQ e filas de espera derivam delas (specs/024-remover-nucleo-antigo,
/// research R4; contracts/assinatura-de-eventos.md).
/// </summary>
internal static class TopologiaMensageria
{
    public const string ExchangeEventos = "banco.eventos.topic";
    public const string ExchangeDlx = "banco.eventos.dlx";

    private const string SufixoDlq = ".dlq";

    /// <summary><c>notificacoes.transferencias.fila</c> + 1000 → <c>notificacoes.transferencias.espera.1000</c>.</summary>
    public static string FilaEspera(string fila, int intervaloMs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fila);
        return $"{Raiz(fila)}.espera.{intervaloMs}";
    }

    /// <summary><c>notificacoes.transferencias.fila</c> → <c>notificacoes.transferencias.dlq</c>.</summary>
    public static string FilaDlq(AssinaturaDeEventos assinatura)
    {
        ArgumentNullException.ThrowIfNull(assinatura);
        return Raiz(assinatura.Fila) + SufixoDlq;
    }

    /// <summary><c>transferencia.concluida</c> → <c>transferencia.concluida.dlq</c>.</summary>
    public static string RoutingKeyDlq(AssinaturaDeEventos assinatura)
    {
        ArgumentNullException.ThrowIfNull(assinatura);
        return assinatura.RoutingKey + SufixoDlq;
    }

    public static Dictionary<string, object?> ArgumentosFilaPrincipal(AssinaturaDeEventos assinatura)
    {
        ArgumentNullException.ThrowIfNull(assinatura);
        return new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = ExchangeDlx,
            ["x-dead-letter-routing-key"] = RoutingKeyDlq(assinatura),
        };
    }

    /// <summary>Ao expirar o TTL, a mensagem volta pela exchange padrão para a fila principal.</summary>
    public static Dictionary<string, object?> ArgumentosFilaEspera(AssinaturaDeEventos assinatura, int intervaloMs)
    {
        ArgumentNullException.ThrowIfNull(assinatura);
        return new Dictionary<string, object?>
        {
            ["x-message-ttl"] = intervaloMs,
            ["x-dead-letter-exchange"] = string.Empty,
            ["x-dead-letter-routing-key"] = assinatura.Fila,
        };
    }

    public static async Task DeclararAsync(
        IChannel canal, IReadOnlyList<AssinaturaDeEventos> assinaturas, IReadOnlyList<int> intervalosMs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(canal);
        ArgumentNullException.ThrowIfNull(assinaturas);
        ArgumentNullException.ThrowIfNull(intervalosMs);

        await canal.ExchangeDeclareAsync(ExchangeEventos, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await canal.ExchangeDeclareAsync(ExchangeDlx, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        foreach (var assinatura in assinaturas)
        {
            await canal.QueueDeclareAsync(assinatura.Fila, durable: true, exclusive: false, autoDelete: false,
                ArgumentosFilaPrincipal(assinatura), cancellationToken: cancellationToken);
            await canal.QueueBindAsync(assinatura.Fila, ExchangeEventos, assinatura.RoutingKey, cancellationToken: cancellationToken);

            var filaDlq = FilaDlq(assinatura);
            await canal.QueueDeclareAsync(filaDlq, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await canal.QueueBindAsync(filaDlq, ExchangeDlx, RoutingKeyDlq(assinatura), cancellationToken: cancellationToken);

            if (!assinatura.ComFilasEspera)
            {
                continue;
            }

            foreach (var intervalo in Intervalos(assinatura, intervalosMs).Distinct())
            {
                await canal.QueueDeclareAsync(FilaEspera(assinatura.Fila, intervalo), durable: true, exclusive: false, autoDelete: false,
                    ArgumentosFilaEspera(assinatura, intervalo), cancellationToken: cancellationToken);
            }
        }
    }

    /// <summary>Intervalos da assinatura (specs/025-bandeira-externa, R7) ou, sem eles, o padrão da mensageria.</summary>
    public static IReadOnlyList<int> Intervalos(AssinaturaDeEventos assinatura, IReadOnlyList<int> padrao)
    {
        ArgumentNullException.ThrowIfNull(assinatura);
        return assinatura.IntervalosNovaTentativaMs ?? padrao;
    }

    /// <summary>Fila sem o sufixo <c>.fila</c> (uma fila sem ele fica como está).</summary>
    private static string Raiz(string fila) =>
        fila.EndsWith(AssinaturaDeEventos.SufixoFila, StringComparison.Ordinal) ? fila[..^AssinaturaDeEventos.SufixoFila.Length] : fila;
}
