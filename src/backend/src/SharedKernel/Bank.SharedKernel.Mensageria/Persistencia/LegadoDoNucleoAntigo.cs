using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Bank.SharedKernel.Mensageria.Persistencia;

/// <summary>
/// O que a mensageria herda do núcleo antigo no <c>public</c> (specs/024-remover-nucleo-antigo, research R7;
/// contracts/migracoes-na-inicializacao.md, "Legado da mensageria"): o histórico de migrations, as duas tabelas do
/// outbox e a função de imutabilidade sem trigger. Todo o SQL está em arquivos fixos, com <c>public</c> escrito
/// literalmente.
/// </summary>
internal sealed class LegadoDoNucleoAntigo : ILegadoDeMigracoes<MensageriaDbContext>
{
    public const string ArquivoExiste = "Consultas/ExisteHistoricoDoNucleoAntigo.sql";
    public const string ArquivoLer = "Consultas/LerHistoricoDoNucleoAntigo.sql";
    public const string ArquivoAssumir = "Migracoes/AssumirOutboxDoNucleoAntigo.sql";

    public async Task<IReadOnlyCollection<string>?> LerHistoricoAsync(MensageriaDbContext contexto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contexto);

        var existe = await contexto.Database.SqlQueryRaw<bool>(SqlEmbutido.Ler(ArquivoExiste)).SingleAsync(cancellationToken);
        if (!existe)
        {
            return null;
        }

        return await contexto.Database.SqlQueryRaw<string>(SqlEmbutido.Ler(ArquivoLer)).ToListAsync(cancellationToken);
    }

    public async Task AssumirAsync(MensageriaDbContext contexto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        await contexto.Database.ExecuteSqlRawAsync(SqlEmbutido.Ler(ArquivoAssumir), cancellationToken);
    }
}
