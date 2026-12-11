using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Bandeira.Api.Infrastructure.Persistencia;

/// <summary>Banco da bandeira, schema <c>bandeira</c> (data-model §2). Não há nada compartilhado com o Bank.</summary>
internal sealed class BandeiraDbContext(DbContextOptions<BandeiraDbContext> options) : DbContext(options)
{
    public const string Schema = "bandeira";

    public DbSet<CartaoBandeira> Cartoes => Set<CartaoBandeira>();

    public DbSet<AutorizacaoBandeira> Autorizacoes => Set<AutorizacaoBandeira>();

    public DbSet<FaturaEmAtraso> FaturasEmAtraso => Set<FaturaEmAtraso>();

    public DbSet<PagamentoFatura> PagamentosFatura => Set<PagamentoFatura>();

    public DbSet<EstornoBandeira> Estornos => Set<EstornoBandeira>();

    public DbSet<AvisoEstorno> AvisosEstorno => Set<AvisoEstorno>();

    public DbSet<LiberacaoLimite> LiberacoesLimite => Set<LiberacaoLimite>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BandeiraDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<CartaoBandeiraId>().HaveConversion<IdentificadorConverter<CartaoBandeiraId>>();
        configurationBuilder.Properties<AutorizacaoBandeiraId>().HaveConversion<IdentificadorConverter<AutorizacaoBandeiraId>>();
        configurationBuilder.Properties<FaturaEmissorId>().HaveConversion<IdentificadorConverter<FaturaEmissorId>>();
        configurationBuilder.Properties<EstornoBandeiraId>().HaveConversion<IdentificadorConverter<EstornoBandeiraId>>();
        configurationBuilder.Properties<AvisoEstornoId>().HaveConversion<IdentificadorConverter<AvisoEstornoId>>();
        configurationBuilder.Properties<LiberacaoEmissorId>().HaveConversion<IdentificadorConverter<LiberacaoEmissorId>>();
    }
}

/// <summary>Grava o identificador tipado como <c>uuid</c>.</summary>
internal sealed class IdentificadorConverter<TId>() : ValueConverter<TId, Guid>(id => id.Valor, valor => Criar(valor))
    where TId : struct, IIdentificador<TId>
{
    // Árvores de expressão não chamam membros estáticos abstratos de interface (CS8927).
    private static TId Criar(Guid valor) => TId.De(valor);
}

/// <summary>Para o <c>dotnet ef</c>: monta o modelo sem conexão real.</summary>
internal sealed class BandeiraDbContextFactory : IDesignTimeDbContextFactory<BandeiraDbContext>
{
    public BandeiraDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<BandeiraDbContext>().UseNpgsql("Host=localhost;Database=bandeira", npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", BandeiraDbContext.Schema)).Options);
}
