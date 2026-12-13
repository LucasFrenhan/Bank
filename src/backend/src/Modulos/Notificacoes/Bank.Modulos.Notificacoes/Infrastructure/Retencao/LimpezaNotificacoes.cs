using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Application.Retencao;
using Bank.Modulos.Notificacoes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Notificacoes.Infrastructure.Retencao;

/// <summary>
/// Retenção das notificações ao cliente (specs/028-notificacoes-clientes, FR-022; research R11): apaga em lotes de
/// <see cref="TamanhoLote"/> as criadas antes de agora − <see cref="NotificacoesOptions.RetencaoDias"/>, até não sobrar
/// nenhuma. O <c>DELETE</c> é idempotente: várias instâncias podem rodar ao mesmo tempo. A leitura já esconde o que venceu,
/// então a limpeza pode atrasar sem expor notificação antiga.
/// </summary>
internal sealed partial class LimpezaNotificacoes(
    NotificacoesDbContext contexto,
    IOptions<NotificacoesOptions> opcoes,
    TimeProvider relogio,
    MetricasNotificacoes metricas,
    ILogger<LimpezaNotificacoes> logger)
{
    public const int TamanhoLote = 1_000;

    /// <summary>Quantidade apagada nesta rodada.</summary>
    public async Task<long> ExecutarAsync(CancellationToken cancellationToken)
    {
        var corte = relogio.GetUtcNow() - opcoes.Value.Retencao;
        long total = 0;
        int apagadas;
        do
        {
            // Npgsql traduz para DELETE ... WHERE id IN (SELECT id ... ORDER BY id LIMIT 1000): ordem estável dos bloqueios.
            apagadas = await contexto.NotificacoesCliente
                .Where(n => n.CriadoEm < corte)
                .OrderBy(n => n.Id)
                .Take(TamanhoLote)
                .ExecuteDeleteAsync(cancellationToken);
            total += apagadas;
        }
        while (apagadas == TamanhoLote);

        metricas.RegistrarClienteRemovidas(total);
        if (total > 0)
        {
            LogRemovidas(logger, total);
        }

        return total;
    }

    [LoggerMessage(EventId = 5123, Level = LogLevel.Information, Message = "Retenção: {Quantidade} notificação(ões) ao cliente apagada(s)")]
    private static partial void LogRemovidas(ILogger logger, long quantidade);
}
