using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Bank.IntegrationTests;

/// <summary>
/// Unidade de trabalho genérica com dois contextos de dados sobre a mesma conexão (specs/018-modulo-identidade,
/// US1; research R2; contracts/unidade-de-trabalho.md, "Garantias"). Banco próprio, com duas tabelas criadas
/// direto pelo teste.
/// </summary>
public sealed class UnidadeDeTrabalhoCompartilhadaTests : IAsyncLifetime
{
    private const string IndiceAlfa = "ux_alfa_itens_nome";
    private const string IndiceBeta = "ux_beta_itens_nome";

    private ServiceProvider _servicos = null!;
    private string _connectionString = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();

        var configuracao = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Bank"] = _connectionString })
            .Build();

        var servicos = new ServiceCollection();
        servicos.AddSingleton<IConfiguration>(configuracao);
        servicos.AddBancoCompartilhado(configuracao)
            .AddContextoDeDados<ContextoAlfa>()
            .AddContextoDeDados<ContextoBeta>();
        _servicos = servicos.BuildServiceProvider(validateScopes: true);

        await using var escopo = _servicos.CreateAsyncScope();
        var alfa = escopo.ServiceProvider.GetRequiredService<ContextoAlfa>();
        await alfa.Database.EnsureCreatedAsync(Ct);
        await alfa.Database.ExecuteSqlRawAsync(
            "CREATE TABLE beta_itens (id uuid PRIMARY KEY, nome text NOT NULL); " +
            $"CREATE UNIQUE INDEX {IndiceBeta} ON beta_itens (nome);",
            Ct);
    }

    public async ValueTask DisposeAsync() => await _servicos.DisposeAsync();

    [Fact]
    public async Task Confirmar_GravaOsDoisContextosJuntos()
    {
        await using (var escopo = _servicos.CreateAsyncScope())
        {
            var (unidade, alfa, beta) = Resolver(escopo);
            await unidade.IniciarAsync(Ct);
            alfa.Itens.Add(new ItemAlfa { Id = Guid.NewGuid(), Nome = "a1" });
            beta.Itens.Add(new ItemBeta { Id = Guid.NewGuid(), Nome = "b1" });

            var confirmacao = await unidade.ConfirmarAsync(Ct);

            Assert.True(confirmacao.Sucesso);
            Assert.Empty(alfa.ChangeTracker.Entries());
            Assert.Empty(beta.ChangeTracker.Entries());
        }

        Assert.Equal((1, 1), await ContarAsync());
    }

    [Fact]
    public async Task Confirmar_ComDuplicidadeNoSegundo_DesfazOPrimeiroEDevolveARestricao()
    {
        await using (var escopo = _servicos.CreateAsyncScope())
        {
            var (_, _, beta) = Resolver(escopo);
            beta.Itens.Add(new ItemBeta { Id = Guid.NewGuid(), Nome = "repetido" });
            await beta.SaveChangesAsync(Ct); // sem unidade: transação implícita, como antes
        }

        await using (var escopo = _servicos.CreateAsyncScope())
        {
            var (unidade, alfa, beta) = Resolver(escopo);
            await unidade.IniciarAsync(Ct);
            alfa.Itens.Add(new ItemAlfa { Id = Guid.NewGuid(), Nome = "a1" });
            beta.Itens.Add(new ItemBeta { Id = Guid.NewGuid(), Nome = "repetido" });

            var confirmacao = await unidade.ConfirmarAsync(Ct);

            Assert.Equal(Confirmacao.Duplicidade(IndiceBeta), confirmacao);
            Assert.Empty(alfa.ChangeTracker.Entries());
            Assert.Empty(beta.ChangeTracker.Entries());
        }

        Assert.Equal((0, 1), await ContarAsync());
    }

    [Fact]
    public async Task Desfazer_DescartaTudo()
    {
        await using (var escopo = _servicos.CreateAsyncScope())
        {
            var (unidade, alfa, beta) = Resolver(escopo);
            await unidade.IniciarAsync(Ct);
            alfa.Itens.Add(new ItemAlfa { Id = Guid.NewGuid(), Nome = "a1" });
            await alfa.SaveChangesAsync(Ct); // gravado dentro da transação
            beta.Itens.Add(new ItemBeta { Id = Guid.NewGuid(), Nome = "b1" });

            await unidade.DesfazerAsync(Ct);

            Assert.Empty(alfa.ChangeTracker.Entries());
            Assert.Empty(beta.ChangeTracker.Entries());
        }

        Assert.Equal((0, 0), await ContarAsync());
    }

    [Fact]
    public async Task Iniciar_DuasVezes_Lanca()
    {
        await using var escopo = _servicos.CreateAsyncScope();
        var (unidade, _, _) = Resolver(escopo);
        await unidade.IniciarAsync(Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => unidade.IniciarAsync(Ct));
    }

    [Fact]
    public async Task Confirmar_SemTransacao_Lanca()
    {
        await using var escopo = _servicos.CreateAsyncScope();
        var (unidade, _, _) = Resolver(escopo);

        await Assert.ThrowsAsync<InvalidOperationException>(() => unidade.ConfirmarAsync(Ct));
    }

    [Fact]
    public async Task SemUnidade_CadaContextoGravaComoAntes()
    {
        await using (var escopo = _servicos.CreateAsyncScope())
        {
            var (_, alfa, _) = Resolver(escopo);
            alfa.Itens.Add(new ItemAlfa { Id = Guid.NewGuid(), Nome = "solto" });
            await alfa.SaveChangesAsync(Ct);
        }

        Assert.Equal((1, 0), await ContarAsync());
    }

    private static (IUnidadeDeTrabalho Unidade, ContextoAlfa Alfa, ContextoBeta Beta) Resolver(AsyncServiceScope escopo) =>
        (escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>(),
         escopo.ServiceProvider.GetRequiredService<ContextoAlfa>(),
         escopo.ServiceProvider.GetRequiredService<ContextoBeta>());

    private async Task<(long Alfa, long Beta)> ContarAsync()
    {
        await using var conexao = new NpgsqlConnection(_connectionString);
        await conexao.OpenAsync(Ct);
        await using var comando = new NpgsqlCommand("SELECT (SELECT count(*) FROM alfa_itens), (SELECT count(*) FROM beta_itens)", conexao);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        await leitor.ReadAsync(Ct);
        return (leitor.GetInt64(0), leitor.GetInt64(1));
    }

    private sealed class ItemAlfa
    {
        public Guid Id { get; set; }

        public string Nome { get; set; } = string.Empty;
    }

    private sealed class ItemBeta
    {
        public Guid Id { get; set; }

        public string Nome { get; set; } = string.Empty;
    }

    private sealed class ContextoAlfa(DbContextOptions<ContextoAlfa> opcoes) : DbContext(opcoes)
    {
        public DbSet<ItemAlfa> Itens => Set<ItemAlfa>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ItemAlfa>(e =>
            {
                e.ToTable("alfa_itens");
                e.Property(i => i.Id).HasColumnName("id");
                e.Property(i => i.Nome).HasColumnName("nome");
                e.HasIndex(i => i.Nome).IsUnique().HasDatabaseName(IndiceAlfa);
            });
        }
    }

    private sealed class ContextoBeta(DbContextOptions<ContextoBeta> opcoes) : DbContext(opcoes)
    {
        public DbSet<ItemBeta> Itens => Set<ItemBeta>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ItemBeta>(e =>
            {
                e.ToTable("beta_itens");
                e.Property(i => i.Id).HasColumnName("id");
                e.Property(i => i.Nome).HasColumnName("nome");
            });
        }
    }
}
