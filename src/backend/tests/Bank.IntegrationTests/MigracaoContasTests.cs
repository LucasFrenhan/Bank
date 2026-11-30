using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Bank.IntegrationTests;

/// <summary>
/// Dados de Contas no schema próprio (specs/019-modulo-contas, US5; FR-019 a FR-022, SC-004, SC-006; research R13):
/// banco populado na versão anterior à extração e banco vazio. Cada teste usa um banco próprio no contêiner
/// compartilhado; os dados são gravados por SQL de teste.
/// </summary>
public class MigracaoContasTests
{
    private const string AntesDaExtracao = "_RemoverColunasAntigasDeOrigem";
    private const string LinhaDeBase = "_LinhaDeBase";

    private static readonly string[] TabelasDeContas = ["bancos", "carteiras", "contas_externas", "lancamentos"];

    private static readonly string[] ChavesRemovidas =
    [
        "fk_cobrancas_carteiras", "fk_recebiveis_carteiras", "fk_transferencias_carteira_destino", "fk_transferencias_carteira_origem",
    ];

    private static readonly string[] ChavesInternas =
    [
        "fk_carteiras_bancos_codigo_banco", "fk_contas_externas_bancos_codigo_banco", "fk_lancamentos_carteiras",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BancoPopulado_MoveTabelasSequenciaEFuncoes_SemPerderNada()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarNucleoAsync(connectionString, await MigracaoDoNucleoAsync(connectionString, AntesDaExtracao));
        await PopularAsync(connectionString);
        var antes = await FotografarAsync(connectionString, "public");
        var ultimoNumero = await UltimoNumeroAsync(connectionString, "public");

        await MigrarTudoAsync(connectionString);

        Assert.Equal(antes, await FotografarAsync(connectionString, ContasDbContext.Schema));
        Assert.Equal(ultimoNumero, await UltimoNumeroAsync(connectionString, ContasDbContext.Schema));
        await AssertEstadoFinalAsync(connectionString);

        await using var conexao = await AbrirAsync(connectionString);
        Assert.Equal(ultimoNumero + 1, await ContarAsync(conexao, "SELECT nextval('contas.seq_numero_conta_one_bank')"));
        var imutavel = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(conexao, "UPDATE contas.lancamentos SET valor = valor"));
        Assert.Contains("Registro imutável", imutavel.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BancoVazio_CriaTudoNoSchemaCerto()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();

        await MigrarTudoAsync(connectionString);

        await AssertEstadoFinalAsync(connectionString);
    }

    [Fact]
    public async Task Down_DevolveTudoAoSchemaPublic()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarTudoAsync(connectionString);

        await MigrarContasAsync(connectionString, await MigracaoDeContasAsync(connectionString, LinhaDeBase));

        await using var conexao = await AbrirAsync(connectionString);
        foreach (var tabela in TabelasDeContas)
        {
            Assert.Equal("public", await SchemaDaTabelaAsync(conexao, tabela));
        }

        Assert.Equal("public", await SchemaDaFuncaoAsync(conexao, "calcular_digito_conta"));
        Assert.Equal("impedir_alteracao_de_registro_imutavel", await FuncaoDoTriggerAsync(conexao, "tg_lancamentos_imutavel"));
        Assert.Equal(0, await ContarAsync(conexao, "SELECT count(*) FROM pg_proc WHERE proname = 'impedir_alteracao_de_lancamento'"));
    }

    private static async Task AssertEstadoFinalAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);

        foreach (var tabela in TabelasDeContas)
        {
            Assert.Equal(ContasDbContext.Schema, await SchemaDaTabelaAsync(conexao, tabela));
        }

        Assert.Equal(1, await ContarAsync(conexao,
            "SELECT count(*) FROM information_schema.sequences WHERE sequence_schema = 'contas' AND sequence_name = 'seq_numero_conta_one_bank'"));
        Assert.Equal(ContasDbContext.Schema, await SchemaDaFuncaoAsync(conexao, "calcular_digito_conta"));
        Assert.Equal(ContasDbContext.Schema, await SchemaDaFuncaoAsync(conexao, "impedir_alteracao_de_lancamento"));

        // Nenhuma chave estrangeira cruza schemas; as internas de Contas continuam, dentro de contas.
        Assert.Equal(0, await ContarAsync(conexao, """
            SELECT count(*) FROM pg_constraint c
            JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
            JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
            WHERE c.contype = 'f' AND no.nspname <> nd.nspname
            """));
        Assert.Equal(0, await ContarAsync(conexao, "SELECT count(*) FROM pg_constraint WHERE contype = 'f' AND conname = ANY(@nomes)", ("nomes", ChavesRemovidas)));
        Assert.Equal(ChavesInternas.Length, await ContarAsync(conexao, """
            SELECT count(*) FROM pg_constraint c JOIN pg_namespace n ON n.oid = c.connamespace
            WHERE c.contype = 'f' AND n.nspname = 'contas' AND c.conname = ANY(@nomes)
            """, ("nomes", ChavesInternas)));

        // Imutabilidade: lançamentos com a função de contas; transferências continuam com a de public.
        Assert.Equal("impedir_alteracao_de_lancamento", await FuncaoDoTriggerAsync(conexao, "tg_lancamentos_imutavel"));
        Assert.Equal("impedir_alteracao_de_registro_imutavel", await FuncaoDoTriggerAsync(conexao, "tg_transferencias_imutavel"));
        Assert.Equal(2, await ContarAsync(conexao, """
            SELECT count(*) FROM pg_constraint
            WHERE conname IN ('ck_carteiras_digito_conta', 'ck_contas_externas_digito_conta')
              AND pg_get_constraintdef(oid) LIKE '%contas.calcular_digito_conta%'
            """));

        Assert.Equal(2, await ContarAsync(conexao, """
            SELECT count(*) FROM contas."__EFMigrationsHistory"
            WHERE "MigrationId" LIKE '%_LinhaDeBase' OR "MigrationId" LIKE '%_MoverParaSchemaContas'
            """));
    }

    /// <summary>Duas carteiras com abertura, uma transferência entre elas e uma conta externa, como na versão anterior.</summary>
    private static async Task PopularAsync(string connectionString)
    {
        var agora = DateTimeOffset.UtcNow;
        await using var conexao = await AbrirAsync(connectionString);
        var carteiras = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            var carteira = Guid.CreateVersion7(agora.AddSeconds(i));
            carteiras.Add(carteira);
            await ExecutarAsync(conexao, """
                WITH numero AS (SELECT lpad(nextval('seq_numero_conta_one_bank')::text, 8, '0') AS valor)
                INSERT INTO carteiras (id, usuario_id, saldo, moeda, atualizado_em, codigo_banco, agencia, numero_conta, digito_conta, tipo_conta_bancaria)
                SELECT @id, @usuario, 10.00, 'BRL', @agora, '001', '0001', numero.valor, calcular_digito_conta('0001', numero.valor), 'conta_corrente'
                FROM numero
                """, ("id", carteira), ("usuario", Guid.CreateVersion7()), ("agora", agora));
            await ExecutarAsync(conexao, """
                INSERT INTO lancamentos (id, carteira_id, tipo, direcao, valor, descricao, criado_em)
                VALUES (@id, @carteira, 'Abertura', 'Entrada', 10.00, 'Saldo inicial de demonstração', @agora)
                """, ("id", Guid.CreateVersion7(agora.AddSeconds(i))), ("carteira", carteira), ("agora", agora));
        }

        var transferencia = Guid.CreateVersion7(agora.AddSeconds(5));
        await ExecutarAsync(conexao, """
            INSERT INTO transferencias (id, chave_idempotencia, carteira_origem_id, carteira_destino_id, valor, status, criado_em)
            VALUES (@id, gen_random_uuid(), @origem, @destino, 3.00, 'Concluida', @agora)
            """, ("id", transferencia), ("origem", carteiras[0]), ("destino", carteiras[1]), ("agora", agora));
        foreach (var (carteira, direcao, segundos) in new[] { (carteiras[0], "Saida", 6), (carteiras[1], "Entrada", 7) })
        {
            await ExecutarAsync(conexao, """
                INSERT INTO lancamentos (id, carteira_id, tipo, direcao, valor, tipo_origem, origem_id, criado_em)
                VALUES (@id, @carteira, 'Transferencia', @direcao, 3.00, 'Transferencia', @transferencia, @agora)
                """, ("id", Guid.CreateVersion7(agora.AddSeconds(segundos))), ("carteira", carteira), ("direcao", direcao), ("transferencia", transferencia), ("agora", agora));
        }

        await ExecutarAsync(conexao, """
            INSERT INTO contas_externas (id, codigo_banco, agencia, numero_conta, digito_conta, tipo_conta_bancaria, titular_nome, titular_documento, criado_em)
            VALUES (uuidv7(), '002', '0999', '99000001', calcular_digito_conta('0999', '99000001'), 'conta_corrente', 'Externo', '21098765494', now())
            """);
    }

    /// <summary>Linhas das quatro tabelas de Contas, como texto, a partir do schema onde estão.</summary>
    private static async Task<string> FotografarAsync(string connectionString, string schema)
    {
        await using var conexao = await AbrirAsync(connectionString);
        var partes = new List<string>();
        foreach (var tabela in TabelasDeContas)
        {
            await using var comando = new NpgsqlCommand($"SELECT t::text FROM {schema}.{tabela} t ORDER BY 1", conexao);
            await using var leitor = await comando.ExecuteReaderAsync(Ct);
            while (await leitor.ReadAsync(Ct))
            {
                partes.Add($"{tabela}: {leitor.GetString(0)}");
            }
        }

        Assert.Equal(5 + 2 + 1 + 4, partes.Count); // 5 bancos, 2 carteiras, 1 conta externa, 4 lançamentos
        return string.Join('\n', partes);
    }

    private static async Task<long> UltimoNumeroAsync(string connectionString, string schema)
    {
        await using var conexao = await AbrirAsync(connectionString);
        return await ContarAsync(conexao, $"SELECT last_value FROM {schema}.seq_numero_conta_one_bank");
    }

    private static async Task MigrarTudoAsync(string connectionString)
    {
        await MigrarNucleoAsync(connectionString, null);
        await using (var identidade = new IdentidadeDbContext(new DbContextOptionsBuilder<IdentidadeDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", IdentidadeDbContext.Schema))
            .Options))
        {
            await identidade.GetService<IMigrator>().MigrateAsync(null, Ct);
        }

        await MigrarContasAsync(connectionString, null);
    }

    private static async Task MigrarNucleoAsync(string connectionString, string? alvo)
    {
        await using var contexto = new BankDbContext(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    private static async Task MigrarContasAsync(string connectionString, string? alvo)
    {
        await using var contexto = CriarContas(connectionString);
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    private static async Task<string> MigracaoDoNucleoAsync(string connectionString, string sufixo)
    {
        await using var contexto = new BankDbContext(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static async Task<string> MigracaoDeContasAsync(string connectionString, string sufixo)
    {
        await using var contexto = CriarContas(connectionString);
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static ContasDbContext CriarContas(string connectionString) =>
        new(new DbContextOptionsBuilder<ContasDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ContasDbContext.Schema))
            .Options);

    private static async Task<string?> SchemaDaTabelaAsync(NpgsqlConnection conexao, string tabela)
    {
        await using var comando = new NpgsqlCommand("SELECT table_schema FROM information_schema.tables WHERE table_name = @t", conexao);
        comando.Parameters.AddWithValue("t", tabela);
        return (string?)await comando.ExecuteScalarAsync(Ct);
    }

    private static async Task<string?> SchemaDaFuncaoAsync(NpgsqlConnection conexao, string funcao)
    {
        await using var comando = new NpgsqlCommand(
            "SELECT n.nspname FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE p.proname = @f", conexao);
        comando.Parameters.AddWithValue("f", funcao);
        return (string?)await comando.ExecuteScalarAsync(Ct);
    }

    private static async Task<string?> FuncaoDoTriggerAsync(NpgsqlConnection conexao, string trigger)
    {
        await using var comando = new NpgsqlCommand(
            "SELECT p.proname FROM pg_trigger t JOIN pg_proc p ON p.oid = t.tgfoid WHERE t.tgname = @t AND t.tgenabled = 'O'", conexao);
        comando.Parameters.AddWithValue("t", trigger);
        return (string?)await comando.ExecuteScalarAsync(Ct);
    }

    private static async Task<long> ContarAsync(NpgsqlConnection conexao, string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        return Convert.ToInt64(await comando.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task ExecutarAsync(NpgsqlConnection conexao, string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        await comando.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<NpgsqlConnection> AbrirAsync(string connectionString)
    {
        var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync(Ct);
        return conexao;
    }
}
