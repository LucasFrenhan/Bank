using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Bancos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Contas.Infrastructure.Persistencia;

/// <summary>
/// Contexto de dados de Contas (constituição, Princípio VIII: o módulo é dono dos próprios dados;
/// specs/019-modulo-contas, research R13). Usa a conexão compartilhada do escopo e participa da unidade de trabalho
/// genérica. O schema evolui só pelas migrations deste módulo.
/// </summary>
internal sealed class ContasDbContext(DbContextOptions<ContasDbContext> options) : DbContext(options)
{
    /// <summary>Schema do módulo e do histórico de migrations.</summary>
    public const string Schema = "contas";

    /// <summary>Sequence dos números de conta do banco 001 (specs/012-dados-bancarios-carteira, research R2).</summary>
    public const string SequenceNumeroConta = "seq_numero_conta_one_bank";

    public DbSet<Carteira> Carteiras => Set<Carteira>();

    public DbSet<Lancamento> Lancamentos => Set<Lancamento>();

    public DbSet<Banco> Bancos => Set<Banco>();

    public DbSet<ContaExterna> ContasExternas => Set<ContaExterna>();

    public DbSet<Divida> Dividas => Set<Divida>();

    public DbSet<PagamentoDivida> PagamentosDivida => Set<PagamentoDivida>();

    /// <summary>Identificadores tipados gravados como <c>uuid</c> (issue #43).</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<UsuarioId>().HaveConversion<IdentificadorConverter<UsuarioId>>();
        configurationBuilder.Properties<CarteiraId>().HaveConversion<IdentificadorConverter<CarteiraId>>();
        configurationBuilder.Properties<LancamentoId>().HaveConversion<IdentificadorConverter<LancamentoId>>();
        configurationBuilder.Properties<OrigemId>().HaveConversion<IdentificadorConverter<OrigemId>>();
        configurationBuilder.Properties<ContaExternaId>().HaveConversion<IdentificadorConverter<ContaExternaId>>();
        configurationBuilder.Properties<DividaId>().HaveConversion<IdentificadorConverter<DividaId>>();
        configurationBuilder.Properties<PagamentoDividaId>().HaveConversion<IdentificadorConverter<PagamentoDividaId>>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema); // dados do módulo no schema próprio (FR-019)
        modelBuilder.HasSequence<long>(SequenceNumeroConta)
            .StartsAt(1)
            .IncrementsBy(1)
            .HasMax(ContaBancaria.NumeroMaximo)
            .IsCyclic(false);
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(ContasDbContext).Assembly,
            tipo => tipo.Namespace == typeof(Configuracoes.CarteiraConfiguracao).Namespace);
    }
}
