using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Transferencias.Infrastructure.Persistencia;

/// <summary>Opções de inicialização do banco lidas pelo módulo (mesma seção do núcleo antigo).</summary>
internal sealed class PersistenciaTransferenciasOptions
{
    public const string Secao = "Persistencia";

    public bool AplicarMigracoesNaInicializacao { get; set; }
}

/// <summary>
/// Aplica as migrations de Transferências na inicialização da API (specs/020-modulo-transferencias, research R9 e R11).
/// Registrado depois dos serviços de migrations do núcleo antigo, de Identidade e de Contas, e os serviços hospedados
/// iniciam em sequência: o núcleo migra primeiro, sempre.
/// </summary>
internal sealed class MigracoesTransferenciasNaInicializacao(IServiceScopeFactory scopeFactory, IOptions<PersistenciaTransferenciasOptions> opcoes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!opcoes.Value.AplicarMigracoesNaInicializacao)
        {
            return;
        }

        await using var escopo = scopeFactory.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<TransferenciasDbContext>();
        await contexto.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
