using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Contas.Infrastructure.Persistencia;

/// <summary>Opções de inicialização do banco lidas pelo módulo (mesma seção do núcleo antigo).</summary>
internal sealed class PersistenciaContasOptions
{
    public const string Secao = "Persistencia";

    public bool AplicarMigracoesNaInicializacao { get; set; }

    /// <summary>Cria o lançamento de abertura das carteiras anteriores ao razão (spec 006, FR-016; só fora de Production).</summary>
    public bool CriarLancamentosDeAberturaNaInicializacao { get; set; }
}

/// <summary>
/// Aplica as migrations de Contas na inicialização da API (specs/019-modulo-contas, research R12 e R13). Registrado
/// depois dos serviços de migrations do núcleo antigo e de Identidade, e os serviços hospedados iniciam em sequência: o
/// núcleo migra primeiro, sempre.
/// </summary>
internal sealed class MigracoesContasNaInicializacao(IServiceScopeFactory scopeFactory, IOptions<PersistenciaContasOptions> opcoes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!opcoes.Value.AplicarMigracoesNaInicializacao)
        {
            return;
        }

        await using var escopo = scopeFactory.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<ContasDbContext>();
        await contexto.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
