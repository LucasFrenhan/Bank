using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Sessoes;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Identidade.Infrastructure.Persistencia;

/// <summary>
/// Contexto de dados de Identidade (constituição, Princípio VIII: o módulo é dono dos próprios dados;
/// specs/018-modulo-identidade, research R11). Usa a conexão compartilhada do escopo e participa da unidade de
/// trabalho genérica. O schema evolui só pelas migrations deste módulo.
/// </summary>
internal sealed class IdentidadeDbContext(DbContextOptions<IdentidadeDbContext> options) : DbContext(options)
{
    /// <summary>Schema do módulo e do histórico de migrations.</summary>
    public const string Schema = "identidade";

    public DbSet<Usuario> Usuarios => Set<Usuario>();

    public DbSet<Sessao> Sessoes => Set<Sessao>();

    public DbSet<CredencialRenovacao> CredenciaisRenovacao => Set<CredencialRenovacao>();

    /// <summary>Identificadores tipados gravados como <c>uuid</c> (issue #43).</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<UsuarioId>().HaveConversion<IdentificadorConverter<UsuarioId>>();
        configurationBuilder.Properties<SessaoId>().HaveConversion<IdentificadorConverter<SessaoId>>();
        configurationBuilder.Properties<CredencialRenovacaoId>().HaveConversion<IdentificadorConverter<CredencialRenovacaoId>>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema); // dados do módulo no schema próprio (FR-016)
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(IdentidadeDbContext).Assembly,
            tipo => tipo.Namespace == typeof(Configuracoes.UsuarioConfiguracao).Namespace);
    }
}
