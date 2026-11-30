using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Notificacoes.Infrastructure.Persistencia;

/// <summary>Opções de inicialização do banco lidas pelo módulo (mesma seção do núcleo antigo).</summary>
internal sealed class PersistenciaNotificacoesOptions
{
    public const string Secao = "Persistencia";

    public bool AplicarMigracoesNaInicializacao { get; set; }
}

/// <summary>
/// Aplica as migrations de Notificações na inicialização da API (specs/023-modulo-notificacoes, research R10 e R12).
/// Registrado depois dos serviços de migrations do núcleo antigo e dos outros módulos, e os serviços hospedados iniciam
/// em sequência: o núcleo migra primeiro, sempre (a <c>RemoverNotificacoesDoNucleo</c> roda antes da
/// <c>MoverParaSchemaNotificacoes</c>).
/// </summary>
internal sealed class MigracoesNotificacoesNaInicializacao(IServiceScopeFactory scopeFactory, IOptions<PersistenciaNotificacoesOptions> opcoes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!opcoes.Value.AplicarMigracoesNaInicializacao)
        {
            return;
        }

        await using var escopo = scopeFactory.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<NotificacoesDbContext>();
        await contexto.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
