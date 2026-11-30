using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Cobrancas.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;
using Bank.Modulos.Transferencias.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using static Bank.IntegrationTests.ApiCartoes;

namespace Bank.IntegrationTests;

/// <summary>
/// Dados de Cobranças no schema próprio (specs/022-modulo-cobrancas, US6; FR-022 a FR-025, SC-007; research R13): banco
/// populado na versão da <c>main</c> (anterior a RemoverCobrancasDoNucleo), banco vazio, volta ao schema public e
/// reenvio idempotente de um pagamento e de uma antecipação feitos antes da migração. Os migradores rodam na ordem dos
/// serviços hospedados (research R12): o núcleo antigo, os outros módulos e por fim Cobranças. Cada teste de migração usa
/// um banco próprio no contêiner compartilhado.
/// </summary>
public class MigracaoCobrancasTests
{
    private const string AntesDaExtracao = "_RemoverCartoesDoNucleo";
    private const string LinhaDeBase = "_LinhaDeBase";
    private const string Schema = CobrancasDbContext.Schema;

    private static readonly string[] Tabelas = ["cobrancas", "recebiveis"];

    private static readonly string[] Restricoes =
    [
        "ck_cobrancas_cancelada_coerente", "ck_cobrancas_codigo", "ck_cobrancas_paga_coerente", "ck_cobrancas_recusa_coerente",
        "ck_cobrancas_recusa_motivo", "ck_cobrancas_status", "ck_cobrancas_valor_positivo", "ck_recebiveis_situacao_coerente",
        "ck_recebiveis_valores", "fk_recebiveis_cobrancas",
    ];

    /// <summary>Índices únicos e os das colunas de lojista, pagador, carteira de destino e bandeira (FR-024).</summary>
    private static readonly string[] Indices =
    [
        "ix_cobrancas_carteira_destino_id", "ix_cobrancas_codigo_bandeira", "ix_cobrancas_lojista", "ix_cobrancas_pagador_usuario_id",
        "ux_cobrancas_codigo", "ux_recebiveis_chave", "ux_recebiveis_cobranca_id",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BancoPopulado_MoveTabelas_SemPerderNada()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarAteAMainAsync(connectionString);
        await PopularAsync(connectionString);
        var linhas = await FotografarAsync(connectionString, "public");
        var restricoes = await NomesPorTabelaAsync(connectionString, "public", RestricoesSql);
        var indices = await NomesPorTabelaAsync(connectionString, "public", IndicesSql);

        await MigrarTudoAsync(connectionString);

        Assert.Equal(linhas, await FotografarAsync(connectionString, Schema));
        Assert.Equal(restricoes, await NomesPorTabelaAsync(connectionString, Schema, RestricoesSql));
        Assert.Equal(indices, await NomesPorTabelaAsync(connectionString, Schema, IndicesSql));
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
    public async Task Down_DevolveTabelasAoSchemaPublic()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarTudoAsync(connectionString);

        await MigrarCobrancasAsync(connectionString, await MigracaoDeCobrancasAsync(connectionString, LinhaDeBase));

        await using var conexao = await AbrirAsync(connectionString);
        Assert.All(Tabelas, tabela => Assert.Equal("public", SchemaDaTabela(conexao, tabela)));
        Assert.Equal(0, await ContarAsync(conexao, "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'cobrancas' AND table_name IN ('cobrancas', 'recebiveis')"));
    }

    /// <summary>
    /// Reenvio do pagamento e da antecipação com as chaves usadas antes da migração devolve o resultado original, sem
    /// novo efeito (SC-007).
    /// </summary>
    [Fact]
    public async Task PagamentoEAntecipacaoAnterioresAMigracao_ReenvioDevolveOOriginal()
    {
        await using var factory = new CartoesApiFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        var cobranca = await EmitirAsync(client, lojista, 10m);
        var chavePagamento = Guid.CreateVersion7();
        using var pagamento = await PagarAsync(client, cartao, cobranca, chavePagamento);
        Assert.Equal(HttpStatusCode.OK, pagamento.StatusCode);
        var pago = await pagamento.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var limite = await LimiteDisponivelAsync(client, cartao);
        var recebivel = (await RecebivelDaCobrancaAsync(client, lojista, cobranca)).GetProperty("recebivelId").GetGuid();
        var chaveAntecipacao = Guid.CreateVersion7();
        using var antecipacao = await AnteciparAsync(client, lojista, recebivel, chaveAntecipacao);
        Assert.Equal(HttpStatusCode.OK, antecipacao.StatusCode);
        var antecipado = await antecipacao.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var saldo = await ApiTransferencias.SaldoAsync(client, lojista);

        // Volta ao estado anterior (tabelas em public) e migra de novo, com o pagamento e a antecipação já gravados.
        await MigrarCobrancasAsync(factory.ConnectionString, await MigracaoDeCobrancasAsync(factory.ConnectionString, LinhaDeBase));
        await MigrarCobrancasAsync(factory.ConnectionString, null);

        using var reenvioPagamento = await PagarAsync(client, cartao, cobranca, chavePagamento);
        using var reenvioAntecipacao = await AnteciparAsync(client, lojista, recebivel, chaveAntecipacao);

        Assert.Equal(HttpStatusCode.OK, reenvioPagamento.StatusCode);
        var replay = await reenvioPagamento.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(pago.GetProperty("codigoAutorizacao").GetString(), replay.GetProperty("codigoAutorizacao").GetString());
        Assert.Equal(pago.GetProperty("pagaEm").GetDateTimeOffset(), replay.GetProperty("pagaEm").GetDateTimeOffset());
        Assert.Equal(limite, await LimiteDisponivelAsync(client, cartao));

        Assert.Equal(HttpStatusCode.OK, reenvioAntecipacao.StatusCode);
        var replayAntecipacao = await reenvioAntecipacao.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(antecipado.GetProperty("valorLiquido").GetDecimal(), replayAntecipacao.GetProperty("valorLiquido").GetDecimal());
        Assert.Equal(antecipado.GetProperty("recebidoEm").GetDateTimeOffset(), replayAntecipacao.GetProperty("recebidoEm").GetDateTimeOffset());
        Assert.Equal(saldo, await ApiTransferencias.SaldoAsync(client, lojista));
    }

    private static async Task AssertEstadoFinalAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);

        Assert.All(Tabelas, tabela => Assert.Equal(Schema, SchemaDaTabela(conexao, tabela)));
        Assert.Equal(0, await ContarAsync(conexao, "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name IN ('cobrancas', 'recebiveis')"));
        Assert.Equal(Restricoes, (await NomesPorTabelaAsync(connectionString, Schema, RestricoesSql)).Intersect(Restricoes).Order(StringComparer.Ordinal));
        Assert.Equal(Indices, (await NomesPorTabelaAsync(connectionString, Schema, IndicesSql)).Intersect(Indices).Order(StringComparer.Ordinal));

        // A única chave estrangeira que toca cobrancas.* é a interna, de recebíveis para cobranças (FR-024).
        Assert.Equal(["fk_recebiveis_cobrancas: cobrancas.recebiveis -> cobrancas.cobrancas"], await TextosAsync(conexao, """
            SELECT c.conname || ': ' || no.nspname || '.' || o.relname || ' -> ' || nd.nspname || '.' || d.relname FROM pg_constraint c
            JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
            JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
            WHERE c.contype = 'f' AND (no.nspname = 'cobrancas' OR nd.nspname = 'cobrancas')
            """));

        // Nenhuma chave estrangeira cruza schemas.
        Assert.Equal(0, await ContarAsync(conexao, """
            SELECT count(*) FROM pg_constraint c
            JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
            JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
            WHERE c.contype = 'f' AND no.nspname <> nd.nspname
            """));

        Assert.Equal(2, await ContarAsync(conexao, """
            SELECT count(*) FROM cobrancas."__EFMigrationsHistory"
            WHERE "MigrationId" LIKE '%_LinhaDeBase' OR "MigrationId" LIKE '%_MoverParaSchemaCobrancas'
            """));
    }

    /// <summary>
    /// Na versão da <c>main</c>: cobrança pendente com recusa, paga com recebível pendente, cancelada e paga com recebível
    /// antecipado (com chave).
    /// </summary>
    private static async Task PopularAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await ExecutarAsync(conexao, """
            INSERT INTO cobrancas (id, codigo, lojista_usuario_id, carteira_destino_id, valor, descricao, status, ultima_recusa_motivo, ultima_recusa_em, criado_em)
            VALUES ('019a8f77-0000-7000-8000-0000000001b1', 'VVVBBBB2', '019a8f77-0000-7000-8000-000000000101', '019a8f77-0000-7000-8000-000000000102', 20, 'Pão', 'Pendente', 'CartaoNaoAutorizado', '2027-03-01T12:00:00Z', '2027-03-01T12:00:00Z');

            INSERT INTO cobrancas (id, codigo, lojista_usuario_id, carteira_destino_id, valor, descricao, status, pagador_usuario_id, codigo_bandeira, ultimos_digitos_cartao, codigo_autorizacao, paga_em, criado_em)
            VALUES ('019a8f77-0000-7000-8000-0000000001b2', 'VVVBBBB3', '019a8f77-0000-7000-8000-000000000101', '019a8f77-0000-7000-8000-000000000102', 10, 'Café', 'Paga', '019a8f77-0000-7000-8000-000000000103', '001', '7899', 'ABC123', '2027-03-01T12:00:00Z', '2027-03-01T12:00:00Z');

            INSERT INTO cobrancas (id, codigo, lojista_usuario_id, carteira_destino_id, valor, descricao, status, cancelada_em, criado_em)
            VALUES ('019a8f77-0000-7000-8000-0000000001b3', 'VVVBBBB4', '019a8f77-0000-7000-8000-000000000101', '019a8f77-0000-7000-8000-000000000102', 30, 'Bolo', 'Cancelada', '2027-03-02T12:00:00Z', '2027-03-01T12:00:00Z');

            INSERT INTO cobrancas (id, codigo, lojista_usuario_id, carteira_destino_id, valor, descricao, status, pagador_usuario_id, codigo_bandeira, ultimos_digitos_cartao, codigo_autorizacao, paga_em, criado_em)
            VALUES ('019a8f77-0000-7000-8000-0000000001b4', 'VVVBBBB5', '019a8f77-0000-7000-8000-000000000101', '019a8f77-0000-7000-8000-000000000102', 100, 'Torta', 'Paga', '019a8f77-0000-7000-8000-000000000103', '002', '1234', 'DEF456', '2027-03-01T13:00:00Z', '2027-03-01T13:00:00Z');

            INSERT INTO recebiveis (id, cobranca_id, lojista_usuario_id, carteira_id, valor_bruto, taxa, valor_liquido, data_prevista, situacao, criado_em)
            VALUES ('019a8f77-0000-7000-8000-0000000001c1', '019a8f77-0000-7000-8000-0000000001b2', '019a8f77-0000-7000-8000-000000000101', '019a8f77-0000-7000-8000-000000000102', 10, 0, 10, '2027-04-12', 'Pendente', '2027-03-01T12:00:00Z');

            INSERT INTO recebiveis (id, cobranca_id, lojista_usuario_id, carteira_id, valor_bruto, taxa, valor_liquido, data_prevista, situacao, criado_em, recebido_em, chave_idempotencia)
            VALUES ('019a8f77-0000-7000-8000-0000000001c2', '019a8f77-0000-7000-8000-0000000001b4', '019a8f77-0000-7000-8000-000000000101', '019a8f77-0000-7000-8000-000000000102', 100, 2, 98, '2027-04-12', 'Antecipado', '2027-03-01T13:00:00Z', '2027-03-02T10:00:00Z', '019a8f77-0000-7000-8000-0000000001d1');
            """);
    }

    /// <summary>Linhas das duas tabelas, como texto, a partir do schema onde estão.</summary>
    private static async Task<string> FotografarAsync(string connectionString, string schema)
    {
        await using var conexao = await AbrirAsync(connectionString);
        var linhas = new List<string>();
        foreach (var tabela in Tabelas)
        {
            linhas.AddRange(await TextosAsync(conexao, $"SELECT '{tabela}: ' || t::text FROM {schema}.{tabela} t ORDER BY 1"));
        }

        Assert.Equal(6, linhas.Count); // 4 cobranças, 2 recebíveis
        return string.Join('\n', linhas);
    }

    private const string RestricoesSql = """
        SELECT c.conname FROM pg_constraint c
        JOIN pg_class t ON t.oid = c.conrelid JOIN pg_namespace n ON n.oid = t.relnamespace
        WHERE n.nspname = @schema AND t.relname = ANY(@tabelas) AND c.contype <> 'n' ORDER BY 1 -- sem os NOT NULL (PostgreSQL 18)
        """;

    private const string IndicesSql = "SELECT indexname FROM pg_indexes WHERE schemaname = @schema AND tablename = ANY(@tabelas) ORDER BY 1";

    private static async Task<string[]> NomesPorTabelaAsync(string connectionString, string schema, string sql)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await using var comando = new NpgsqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("schema", schema);
        comando.Parameters.AddWithValue("tabelas", Tabelas);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        var nomes = new List<string>();
        while (await leitor.ReadAsync(Ct))
        {
            nomes.Add(leitor.GetString(0));
        }

        return [.. nomes];
    }

    /// <summary>Versão da <c>main</c>: núcleo até RemoverCartoesDoNucleo e os outros módulos completos.</summary>
    private static async Task MigrarAteAMainAsync(string connectionString)
    {
        await MigrarNucleoAsync(connectionString, await MigracaoDoNucleoAsync(connectionString, AntesDaExtracao));
        await MigrarOutrosModulosAsync(connectionString);
    }

    private static async Task MigrarTudoAsync(string connectionString)
    {
        await MigrarNucleoAsync(connectionString, null);
        await MigrarOutrosModulosAsync(connectionString);
        await MigrarCobrancasAsync(connectionString, null);
    }

    private static async Task MigrarOutrosModulosAsync(string connectionString)
    {
        await MigrarAsync(new IdentidadeDbContext(Opcoes<IdentidadeDbContext>(connectionString, IdentidadeDbContext.Schema)));
        await MigrarAsync(new ContasDbContext(Opcoes<ContasDbContext>(connectionString, ContasDbContext.Schema)));
        await MigrarAsync(new TransferenciasDbContext(Opcoes<TransferenciasDbContext>(connectionString, TransferenciasDbContext.Schema)));
        await MigrarAsync(new CartoesDbContext(Opcoes<CartoesDbContext>(connectionString, CartoesDbContext.Schema)));
    }

    private static async Task MigrarAsync(DbContext contexto)
    {
        await using (contexto)
        {
            await contexto.GetService<IMigrator>().MigrateAsync(null, Ct);
        }
    }

    private static DbContextOptions<T> Opcoes<T>(string connectionString, string schema)
        where T : DbContext =>
        new DbContextOptionsBuilder<T>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", schema))
            .Options;

    private static async Task MigrarNucleoAsync(string connectionString, string? alvo)
    {
        await using var contexto = new BankDbContext(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    private static async Task MigrarCobrancasAsync(string connectionString, string? alvo)
    {
        await using var contexto = new CobrancasDbContext(Opcoes<CobrancasDbContext>(connectionString, Schema));
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    private static async Task<string> MigracaoDoNucleoAsync(string connectionString, string sufixo)
    {
        await using var contexto = new BankDbContext(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static async Task<string> MigracaoDeCobrancasAsync(string connectionString, string sufixo)
    {
        await using var contexto = new CobrancasDbContext(Opcoes<CobrancasDbContext>(connectionString, Schema));
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static string? SchemaDaTabela(NpgsqlConnection conexao, string tabela)
    {
        using var comando = new NpgsqlCommand("SELECT table_schema FROM information_schema.tables WHERE table_name = @t AND table_schema IN ('public', 'cobrancas')", conexao);
        comando.Parameters.AddWithValue("t", tabela);
        return (string?)comando.ExecuteScalar();
    }

    private static async Task<List<string>> TextosAsync(NpgsqlConnection conexao, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        var textos = new List<string>();
        while (await leitor.ReadAsync(Ct))
        {
            textos.Add(leitor.GetString(0));
        }

        return textos;
    }

    private static async Task<long> ContarAsync(NpgsqlConnection conexao, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task ExecutarAsync(NpgsqlConnection conexao, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        await comando.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<NpgsqlConnection> AbrirAsync(string connectionString)
    {
        var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync(Ct);
        return conexao;
    }
}
