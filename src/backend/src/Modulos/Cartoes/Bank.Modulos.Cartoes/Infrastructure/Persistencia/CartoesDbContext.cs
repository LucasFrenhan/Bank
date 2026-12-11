using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia;

/// <summary>
/// Contexto de dados de Cartões (constituição, Princípio VIII: o módulo é dono dos próprios dados;
/// specs/021-modulo-cartoes, research R12). Usa a conexão compartilhada do escopo e participa da unidade de trabalho
/// genérica. O schema evolui só pelas migrations deste módulo.
/// </summary>
internal sealed class CartoesDbContext(DbContextOptions<CartoesDbContext> options) : DbContext(options)
{
    /// <summary>Schema do módulo e do histórico de migrations.</summary>
    public const string Schema = "cartoes";

    public DbSet<Bandeira> Bandeiras => Set<Bandeira>();

    public DbSet<Cartao> Cartoes => Set<Cartao>();

    public DbSet<AutorizacaoCartao> AutorizacoesCartao => Set<AutorizacaoCartao>();

    public DbSet<CompraCartao> ComprasCartao => Set<CompraCartao>();

    public DbSet<Fatura> Faturas => Set<Fatura>();

    public DbSet<LancamentoFatura> LancamentosFatura => Set<LancamentoFatura>();

    public DbSet<Estorno> Estornos => Set<Estorno>();

    public DbSet<AvisoEstorno> AvisosEstorno => Set<AvisoEstorno>();

    public DbSet<RegistroInicialBandeira> RegistrosIniciaisBandeira => Set<RegistroInicialBandeira>();

    /// <summary>Identificadores tipados gravados como <c>uuid</c> (issue #43).</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<UsuarioId>().HaveConversion<IdentificadorConverter<UsuarioId>>();
        configurationBuilder.Properties<ReferenciaCobranca>().HaveConversion<IdentificadorConverter<ReferenciaCobranca>>();
        configurationBuilder.Properties<CartaoId>().HaveConversion<IdentificadorConverter<CartaoId>>();
        configurationBuilder.Properties<AutorizacaoCartaoId>().HaveConversion<IdentificadorConverter<AutorizacaoCartaoId>>();
        configurationBuilder.Properties<CompraCartaoId>().HaveConversion<IdentificadorConverter<CompraCartaoId>>();
        configurationBuilder.Properties<FaturaId>().HaveConversion<IdentificadorConverter<FaturaId>>();
        configurationBuilder.Properties<LancamentoFaturaId>().HaveConversion<IdentificadorConverter<LancamentoFaturaId>>();
        configurationBuilder.Properties<EstornoId>().HaveConversion<IdentificadorConverter<EstornoId>>();
        configurationBuilder.Properties<EstornoBandeiraId>().HaveConversion<IdentificadorConverter<EstornoBandeiraId>>();
        configurationBuilder.Properties<AvisoEstornoBandeiraId>().HaveConversion<IdentificadorConverter<AvisoEstornoBandeiraId>>();
        configurationBuilder.Properties<CartaoBandeiraId>().HaveConversion<IdentificadorConverter<CartaoBandeiraId>>();
        configurationBuilder.Properties<AutorizacaoBandeiraId>().HaveConversion<IdentificadorConverter<AutorizacaoBandeiraId>>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema); // dados do módulo no schema próprio (research R16)
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(CartoesDbContext).Assembly,
            tipo => tipo.Namespace == typeof(Configuracoes.CartaoConfiguracao).Namespace);
    }
}
