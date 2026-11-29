using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Transferencias.Contratos;
using Bank.Modulos.Transferencias.Domain;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Transferencias.Infrastructure.Persistencia;

/// <summary>
/// Contexto de dados de Transferências (constituição, Princípio VIII: o módulo é dono dos próprios dados;
/// specs/020-modulo-transferencias, research R10). Usa a conexão compartilhada do escopo e participa da unidade de
/// trabalho genérica. O schema evolui só pelas migrations deste módulo.
/// </summary>
internal sealed class TransferenciasDbContext(DbContextOptions<TransferenciasDbContext> options) : DbContext(options)
{
    /// <summary>Schema do módulo e do histórico de migrations.</summary>
    public const string Schema = "transferencias";

    public DbSet<Transferencia> Transferencias => Set<Transferencia>();

    /// <summary>Identificadores tipados gravados como <c>uuid</c> (issue #43).</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<TransferenciaId>().HaveConversion<IdentificadorConverter<TransferenciaId>>();
        configurationBuilder.Properties<CarteiraId>().HaveConversion<IdentificadorConverter<CarteiraId>>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema); // dados do módulo no schema próprio (FR-018)
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(TransferenciasDbContext).Assembly,
            tipo => tipo.Namespace == typeof(Configuracoes.TransferenciaConfiguracao).Namespace);
    }
}
