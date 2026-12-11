using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia;

/// <summary>
/// Contexto de dados de Cobranças (constituição, Princípio VIII: o módulo é dono dos próprios dados;
/// specs/022-modulo-cobrancas, research R7). Usa a conexão compartilhada do escopo e participa da unidade de trabalho
/// genérica. O schema evolui só pelas migrations deste módulo.
/// </summary>
internal sealed class CobrancasDbContext(DbContextOptions<CobrancasDbContext> options) : DbContext(options)
{
    /// <summary>Schema do módulo e do histórico de migrations.</summary>
    public const string Schema = "cobrancas";

    public DbSet<Cobranca> Cobrancas => Set<Cobranca>();

    public DbSet<Recebivel> Recebiveis => Set<Recebivel>();

    public DbSet<EstornoCobranca> EstornosCobranca => Set<EstornoCobranca>();

    /// <summary>Identificadores tipados gravados como <c>uuid</c> (issue #43).</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<UsuarioId>().HaveConversion<IdentificadorConverter<UsuarioId>>();
        configurationBuilder.Properties<CarteiraId>().HaveConversion<IdentificadorConverter<CarteiraId>>();
        configurationBuilder.Properties<CobrancaId>().HaveConversion<IdentificadorConverter<CobrancaId>>();
        configurationBuilder.Properties<RecebivelId>().HaveConversion<IdentificadorConverter<RecebivelId>>();
        configurationBuilder.Properties<EstornoRef>().HaveConversion<IdentificadorConverter<EstornoRef>>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema); // dados do módulo no schema próprio (research R13)
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(CobrancasDbContext).Assembly,
            tipo => tipo.Namespace == typeof(Configuracoes.CobrancaConfiguracao).Namespace);
    }
}
