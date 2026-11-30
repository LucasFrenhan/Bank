using Bank.SharedKernel.Infrastructure.Persistencia;
using Bank.SharedKernel.Mensageria.Transporte;
using Microsoft.EntityFrameworkCore;

namespace Bank.SharedKernel.Mensageria.Persistencia;

/// <summary>
/// Contexto do outbox e dos eventos processados, no schema <c>mensageria</c> (specs/024-remover-nucleo-antigo,
/// research R5; data-model.md). Tabelas compartilhadas por todos os módulos (RN-03), gravadas na transação da operação
/// pela conexão compartilhada. O schema evolui só por migrations (constituição, Restrições Técnicas).
/// </summary>
internal sealed class MensageriaDbContext(DbContextOptions<MensageriaDbContext> options) : DbContext(options)
{
    public const string Schema = "mensageria";

    public DbSet<EventoOutbox> EventosOutbox => Set<EventoOutbox>();

    public DbSet<EventoProcessado> EventosProcessados => Set<EventoProcessado>();

    /// <summary>Identificadores tipados gravados como <c>uuid</c> (issue #43).</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<EventoId>().HaveConversion<IdentificadorConverter<EventoId>>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MensageriaDbContext).Assembly);
    }
}
