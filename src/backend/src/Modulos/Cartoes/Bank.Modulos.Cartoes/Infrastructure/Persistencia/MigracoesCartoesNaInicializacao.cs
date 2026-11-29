using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia;

/// <summary>Opções de inicialização do banco lidas pelo módulo (mesma seção do núcleo antigo).</summary>
internal sealed class PersistenciaCartoesOptions
{
    public const string Secao = "Persistencia";

    public bool AplicarMigracoesNaInicializacao { get; set; }
}

/// <summary>
/// Aplica as migrations de Cartões na inicialização da API (specs/021-modulo-cartoes, research R13 e R16). Registrado
/// depois dos serviços de migrations do núcleo antigo, de Identidade, de Contas e de Transferências, e os serviços
/// hospedados iniciam em sequência: o núcleo migra primeiro, sempre.
/// </summary>
internal sealed class MigracoesCartoesNaInicializacao(IServiceScopeFactory scopeFactory, IOptions<PersistenciaCartoesOptions> opcoes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!opcoes.Value.AplicarMigracoesNaInicializacao)
        {
            return;
        }

        await using var escopo = scopeFactory.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<CartoesDbContext>();
        await contexto.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
