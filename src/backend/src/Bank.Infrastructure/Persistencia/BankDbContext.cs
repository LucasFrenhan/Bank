using Bank.Infrastructure.Mensageria;
using Bank.SharedKernel;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Bank.Infrastructure.Persistencia;

/// <summary>
/// Contexto EF Core do PostgreSQL. O schema evolui só por migrations
/// (constituição, Restrições Técnicas; specs/003-usuarios-carteiras/data-model.md).
/// </summary>
public sealed class BankDbContext(DbContextOptions<BankDbContext> options) : DbContext(options)
{
    public DbSet<EventoOutbox> EventosOutbox => Set<EventoOutbox>();

    public DbSet<EventoProcessado> EventosProcessados => Set<EventoProcessado>();

    /// <summary>Identificadores tipados do Domain gravados como <c>uuid</c> (issue #43).</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<EventoId>().HaveConversion<IdentificadorConverter<EventoId>>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BankDbContext).Assembly);
    }
}
