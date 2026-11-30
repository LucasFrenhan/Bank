using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;
using Bank.Modulos.Transferencias.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Dados de Transferências no schema próprio (specs/020-modulo-transferencias, US5; FR-018 a FR-022, SC-004, SC-006;
/// research R11): banco populado na versão anterior à extração, banco vazio, volta ao schema public e reenvio
/// idempotente de uma transferência gravada antes da migração. Cada teste usa um banco próprio no contêiner compartilhado.
/// </summary>
public class MigracaoTransferenciasTests
{
    private const string AntesDaExtracao = "_RemoverDependenciasDeContas";
    private const string LinhaDeBase = "_LinhaDeBase";
    private const string Schema = TransferenciasDbContext.Schema;

    private static readonly string[] Restricoes =
    [
        "ck_transferencias_origem_diferente_destino", "ck_transferencias_status", "ck_transferencias_valor_positivo", "pk_transferencias",
    ];

    private static readonly string[] Indices =
    [
        "ix_transferencias_carteira_destino_id", "ix_transferencias_origem_criado_em", "pk_transferencias", "ux_transferencias_origem_chave",
    ];

    private static readonly string[] TriggersDeCartoes =
        ["tg_autorizacoes_cartao_imutavel", "tg_compras_cartao_imutavel", "tg_lancamentos_fatura_imutavel"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BancoPopulado_MoveTabelaEProtecao_SemPerderNada()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarNucleoAsync(connectionString, await MigracaoDoNucleoAsync(connectionString, AntesDaExtracao));
        await PopularAsync(connectionString);
        var antes = await FotografarAsync(connectionString, "public");

        await MigrarTudoAsync(connectionString);

        Assert.Equal(antes, await FotografarAsync(connectionString, Schema));
        await AssertEstadoFinalAsync(connectionString);
    }

    [Fact]
    public async Task BancoVazio_CriaTudoNoSchemaCerto()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();

        await MigrarTudoAsync(connectionString);

        await AssertEstadoFinalAsync(connectionString);
    }

    [Fact]
    public async Task Down_DevolveTabelaEProtecaoAoSchemaPublic()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarTudoAsync(connectionString);

        await MigrarTransferenciasAsync(connectionString, await MigracaoDeTransferenciasAsync(connectionString, LinhaDeBase));

        await using var conexao = await AbrirAsync(connectionString);
        Assert.Equal("public", await SchemaDaTabelaAsync(conexao, "transferencias"));
        Assert.Equal("impedir_alteracao_de_registro_imutavel", await FuncaoDoTriggerAsync(conexao, "tg_transferencias_imutavel"));
        Assert.Equal(0, await ContarAsync(conexao, "SELECT count(*) FROM pg_proc WHERE proname = 'impedir_alteracao_de_transferencia'"));
        Assert.Equal(Restricoes, await RestricoesAsync(conexao, "public"));
        Assert.Equal(Indices, await IndicesAsync(conexao, "public"));
    }

    /// <summary>
    /// Reenvio com a chave de uma transferência gravada antes da migração devolve o comprovante original, sem novo débito
    /// (caso-limite da spec; FR-008): a unicidade da chave por origem viaja com a tabela.
    /// </summary>
    [Fact]
    public async Task ReenvioDeTransferenciaAnteriorAMigracao_DevolveOComprovanteOriginal()
    {
        await using var factory = new BankApiFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();
        var pf = await CriarPfAsync(client);
        var pj = await CriarPjAsync(client);
        var chave = Guid.CreateVersion7();
        using var original = await TransferirAsync(client, pf, pj.Documento, 2.50m, chave, "Antes da migração");
        Assert.Equal(HttpStatusCode.Created, original.StatusCode);
        var comprovante = await original.Content.ReadFromJsonAsync<JsonElement>(Ct);

        // Volta ao estado anterior (tabela em public) e migra de novo, com a transferência já gravada.
        await MigrarTransferenciasAsync(factory.ConnectionString, await MigracaoDeTransferenciasAsync(factory.ConnectionString, LinhaDeBase));
        await MigrarTransferenciasAsync(factory.ConnectionString, null);

        using var reenvio = await TransferirAsync(client, pf, pj.Documento, 2.50m, chave, "Antes da migração");

        Assert.Equal(HttpStatusCode.OK, reenvio.StatusCode);
        var replay = await reenvio.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(comprovante.GetProperty("transferenciaId").GetGuid(), replay.GetProperty("transferenciaId").GetGuid());
        Assert.Equal(comprovante.GetProperty("criadoEm").GetDateTimeOffset(), replay.GetProperty("criadoEm").GetDateTimeOffset());
        Assert.Equal((7.50m, 2.50m), (await SaldoAsync(client, pf), await SaldoAsync(client, pj)));
    }

    private static async Task AssertEstadoFinalAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);

        Assert.Equal(Schema, await SchemaDaTabelaAsync(conexao, "transferencias"));
        Assert.Equal(Restricoes, await RestricoesAsync(conexao, Schema));
        Assert.Equal(Indices, await IndicesAsync(conexao, Schema));

        // Nenhuma chave estrangeira cruza schemas, e nenhuma sai ou chega em transferencias.
        Assert.Equal(0, await ContarAsync(conexao, """
            SELECT count(*) FROM pg_constraint c
            JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
            JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
            WHERE c.contype = 'f' AND (no.nspname <> nd.nspname OR no.nspname = 'transferencias' OR nd.nspname = 'transferencias')
            """));

        // Imutabilidade com a função do módulo; os triggers de Cartões continuam com a de public (FR-021).
        Assert.Equal("impedir_alteracao_de_transferencia", await FuncaoDoTriggerAsync(conexao, "tg_transferencias_imutavel"));
        Assert.Equal(Schema, await SchemaDaFuncaoAsync(conexao, "impedir_alteracao_de_transferencia"));
        foreach (var trigger in TriggersDeCartoes)
        {
            Assert.Equal("impedir_alteracao_de_registro_imutavel", await FuncaoDoTriggerAsync(conexao, trigger));
        }

        // Inserir continua permitido; alterar e apagar, não (o trigger é por linha, então precisa de uma).
        await ExecutarAsync(conexao, """
            INSERT INTO transferencias.transferencias (id, chave_idempotencia, carteira_origem_id, carteira_destino_id, valor, status, criado_em)
            VALUES (uuidv7(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1.00, 'Concluida', now())
            """);
        var alteracao = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(conexao, "UPDATE transferencias.transferencias SET descricao = 'x'"));
        Assert.Contains("Registro imutável", alteracao.MessageText, StringComparison.Ordinal);
        var exclusao = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(conexao, "DELETE FROM transferencias.transferencias"));
        Assert.Contains("Registro imutável", exclusao.MessageText, StringComparison.Ordinal);

        Assert.Equal(2, await ContarAsync(conexao, """
            SELECT count(*) FROM transferencias."__EFMigrationsHistory"
            WHERE "MigrationId" LIKE '%_LinhaDeBase' OR "MigrationId" LIKE '%_MoverParaSchemaTransferencias'
            """));
    }

    /// <summary>Duas transferências, com e sem descrição, gravadas como na versão anterior (sem chave estrangeira).</summary>
    private static async Task PopularAsync(string connectionString)
    {
        var agora = DateTimeOffset.UtcNow;
        await using var conexao = await AbrirAsync(connectionString);
        foreach (var (segundos, descricao) in new[] { (0, (object)"Almoço"), (1, DBNull.Value) })
        {
            await ExecutarAsync(conexao, """
                INSERT INTO transferencias (id, chave_idempotencia, carteira_origem_id, carteira_destino_id, valor, descricao, status, criado_em)
                VALUES (@id, gen_random_uuid(), @origem, @destino, 3.00, @descricao, 'Concluida', @agora)
                """,
                ("id", Guid.CreateVersion7(agora.AddSeconds(segundos))), ("origem", Guid.CreateVersion7()), ("destino", Guid.CreateVersion7()),
                ("descricao", descricao), ("agora", agora));
        }
    }

    /// <summary>Linhas da tabela de transferências, como texto, a partir do schema onde está.</summary>
    private static async Task<string> FotografarAsync(string connectionString, string schema)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await using var comando = new NpgsqlCommand($"SELECT t::text FROM {schema}.transferencias t ORDER BY 1", conexao);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        var linhas = new List<string>();
        while (await leitor.ReadAsync(Ct))
        {
            linhas.Add(leitor.GetString(0));
        }

        Assert.Equal(2, linhas.Count);
        return string.Join('\n', linhas);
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

        await using (var contas = new ContasDbContext(new DbContextOptionsBuilder<ContasDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ContasDbContext.Schema))
            .Options))
        {
            await contas.GetService<IMigrator>().MigrateAsync(null, Ct);
        }

        await MigrarTransferenciasAsync(connectionString, null);
    }

    private static async Task MigrarNucleoAsync(string connectionString, string? alvo)
    {
        await using var contexto = new BankDbContext(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    private static async Task MigrarTransferenciasAsync(string connectionString, string? alvo)
    {
        await using var contexto = CriarTransferencias(connectionString);
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    private static async Task<string> MigracaoDoNucleoAsync(string connectionString, string sufixo)
    {
        await using var contexto = new BankDbContext(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static async Task<string> MigracaoDeTransferenciasAsync(string connectionString, string sufixo)
    {
        await using var contexto = CriarTransferencias(connectionString);
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static TransferenciasDbContext CriarTransferencias(string connectionString) =>
        new(new DbContextOptionsBuilder<TransferenciasDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .Options);

    private static async Task<string[]> RestricoesAsync(NpgsqlConnection conexao, string schema) =>
        await NomesAsync(conexao, """
            SELECT c.conname FROM pg_constraint c
            JOIN pg_class t ON t.oid = c.conrelid JOIN pg_namespace n ON n.oid = t.relnamespace
            WHERE n.nspname = @schema AND t.relname = 'transferencias' AND c.contype <> 'n' ORDER BY 1 -- sem os NOT NULL (PostgreSQL 18)
            """, schema);

    private static async Task<string[]> IndicesAsync(NpgsqlConnection conexao, string schema) =>
        await NomesAsync(conexao, "SELECT indexname FROM pg_indexes WHERE schemaname = @schema AND tablename = 'transferencias' ORDER BY 1", schema);

    private static async Task<string[]> NomesAsync(NpgsqlConnection conexao, string sql, string schema)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("schema", schema);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        var nomes = new List<string>();
        while (await leitor.ReadAsync(Ct))
        {
            nomes.Add(leitor.GetString(0));
        }

        return [.. nomes];
    }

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

    private static async Task<long> ContarAsync(NpgsqlConnection conexao, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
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
