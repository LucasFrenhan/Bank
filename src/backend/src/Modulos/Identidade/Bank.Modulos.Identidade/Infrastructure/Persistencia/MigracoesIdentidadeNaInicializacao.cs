using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Identidade.Infrastructure.Persistencia;

/// <summary>Opções de inicialização do banco lidas pelo módulo (mesma seção do núcleo antigo).</summary>
internal sealed class PersistenciaIdentidadeOptions
{
    public const string Secao = "Persistencia";

    public bool AplicarMigracoesNaInicializacao { get; set; }
}

/// <summary>
/// Aplica as migrations de Identidade na inicialização da API (specs/018-modulo-identidade, research R11). Registrado
/// depois do serviço de migrations do núcleo antigo, e os serviços hospedados iniciam em sequência: o núcleo migra
/// primeiro, sempre.
/// </summary>
internal sealed class MigracoesIdentidadeNaInicializacao(IServiceScopeFactory scopeFactory, IOptions<PersistenciaIdentidadeOptions> opcoes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!opcoes.Value.AplicarMigracoesNaInicializacao)
        {
            return;
        }

        await using var escopo = scopeFactory.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<IdentidadeDbContext>();
        await contexto.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
