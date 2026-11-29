using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia;

/// <summary>Opções de inicialização do banco lidas pelo módulo (mesma seção do núcleo antigo).</summary>
internal sealed class PersistenciaCobrancasOptions
{
    public const string Secao = "Persistencia";

    public bool AplicarMigracoesNaInicializacao { get; set; }
}

/// <summary>
/// Aplica as migrations de Cobranças na inicialização da API (specs/022-modulo-cobrancas, research R12 e R13).
/// Registrado depois dos serviços de migrations do núcleo antigo e dos outros módulos, e os serviços hospedados iniciam
/// em sequência: o núcleo migra primeiro, sempre (a <c>RemoverCobrancasDoNucleo</c> roda antes da
/// <c>MoverParaSchemaCobrancas</c>).
/// </summary>
internal sealed class MigracoesCobrancasNaInicializacao(IServiceScopeFactory scopeFactory, IOptions<PersistenciaCobrancasOptions> opcoes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!opcoes.Value.AplicarMigracoesNaInicializacao)
        {
            return;
        }

        await using var escopo = scopeFactory.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<CobrancasDbContext>();
        await contexto.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
