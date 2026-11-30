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
using static Bank.IntegrationTests.ApiCartoes;

namespace Bank.IntegrationTests;

/// <summary>
/// Dados de Cartões no schema próprio (specs/021-modulo-cartoes, US5; FR-019 a FR-024, SC-004, SC-006; research R16):
/// banco populado na versão da <c>main</c> (anterior a RemoverFksDeCartoesParaCobrancas), banco vazio, volta ao schema
/// public, reenvio idempotente de um pagamento de cobrança feito antes da migração e detalhe de uma cobrança paga antes.
/// Cada teste de migração usa um banco próprio no contêiner compartilhado.
/// </summary>
public class MigracaoCartoesTests
{
    private const string AntesDaExtracao = "_RemoverTransferenciasDoNucleo";
    private const string LinhaDeBase = "_LinhaDeBase";
    private const string Schema = CartoesDbContext.Schema;

    private static readonly string[] Tabelas = ["autorizacoes_cartao", "bandeiras", "cartoes", "compras_cartao", "faturas", "lancamentos_fatura"];

    private static readonly string[] Triggers = ["tg_autorizacoes_cartao_imutavel", "tg_compras_cartao_imutavel", "tg_lancamentos_fatura_imutavel"];

    /// <summary>As duas chaves estrangeiras para cobranças, que saem antes da mudança de schema (FR-022).</summary>
    private static readonly string[] FksParaCobrancas = ["fk_autorizacoes_cartao_cobrancas", "fk_compras_cartao_cobrancas"];

    private static readonly string[] IndicesUnicos = ["ux_autorizacoes_cartao_chave", "ux_cartoes_impressao_digital", "ux_cartoes_usuario_id", "ux_faturas_chave"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BancoPopulado_MoveTabelasEProtecao_SemPerderNada()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarNucleoAsync(connectionString, await MigracaoDoNucleoAsync(connectionString, AntesDaExtracao));
        await PopularAsync(connectionString);
        var linhas = await FotografarAsync(connectionString, "public");
        var restricoes = await NomesPorTabelaAsync(connectionString, "public", RestricoesSql);
        var indices = await NomesPorTabelaAsync(connectionString, "public", IndicesSql);

        await MigrarTudoAsync(connectionString);

        Assert.Equal(linhas, await FotografarAsync(connectionString, Schema));
        Assert.Equal(restricoes.Except(FksParaCobrancas), await NomesPorTabelaAsync(connectionString, Schema, RestricoesSql));
        Assert.Equal(indices, await NomesPorTabelaAsync(connectionString, Schema, IndicesSql));
        await AssertEstadoFinalAsync(connectionString);

        // Inserir continua permitido; alterar e apagar registros de cartão, não.
        await using var conexao = await AbrirAsync(connectionString);
        foreach (var comando in new[] { "UPDATE cartoes.compras_cartao SET descricao = 'x'", "DELETE FROM cartoes.compras_cartao", "UPDATE cartoes.autorizacoes_cartao SET valor = 2", "DELETE FROM cartoes.lancamentos_fatura" })
        {
            var erro = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(conexao, comando));
            Assert.Contains("Registro imutável", erro.MessageText, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task BancoVazio_CriaTudoNoSchemaCerto()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();

        await MigrarTudoAsync(connectionString);

        await AssertEstadoFinalAsync(connectionString);
        Assert.Equal(IndicesUnicos, (await NomesPorTabelaAsync(connectionString, Schema, IndicesSql)).Intersect(IndicesUnicos).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Down_DevolveTabelasEProtecaoAoSchemaPublic()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarTudoAsync(connectionString);

        await MigrarCartoesAsync(connectionString, await MigracaoDeCartoesAsync(connectionString, LinhaDeBase));

        await using var conexao = await AbrirAsync(connectionString);
        Assert.All(Tabelas, tabela => Assert.Equal("public", SchemaDaTabela(conexao, tabela)));
        Assert.All(Triggers, trigger => Assert.Equal("public.impedir_alteracao_de_registro_imutavel", FuncaoDoTrigger(conexao, trigger)));
        Assert.Equal(0, await ContarAsync(conexao, "SELECT count(*) FROM pg_proc WHERE proname = 'impedir_alteracao_de_registro_de_cartao'"));
    }

    /// <summary>
    /// Reenvio do pagamento de cobrança com a chave usada antes da migração devolve o pagamento original, sem novo consumo
    /// de limite, e o detalhe da cobrança paga antes mostra a bandeira (FR-009, FR-010; casos-limite da spec).
    /// </summary>
    [Fact]
    public async Task PagamentoAnteriorAMigracao_ReenvioDevolveOOriginal_EDetalheMostraABandeira()
    {
        await using var factory = new CartoesApiFactory();
        await factory.InitializeAsync();
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        var cobranca = await EmitirAsync(client, lojista, 10m);
        var chave = Guid.CreateVersion7();
        using var original = await PagarAsync(client, cartao, cobranca, chave);
        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        var pagamento = await original.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var limite = await LimiteDisponivelAsync(client, cartao);

        // Volta ao estado anterior (tabelas em public) e migra de novo, com o pagamento já gravado.
        await MigrarCartoesAsync(factory.ConnectionString, await MigracaoDeCartoesAsync(factory.ConnectionString, LinhaDeBase));
        await MigrarCartoesAsync(factory.ConnectionString, null);

        using var reenvio = await PagarAsync(client, cartao, cobranca, chave);

        Assert.Equal(HttpStatusCode.OK, reenvio.StatusCode);
        var replay = await reenvio.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(pagamento.GetProperty("codigoAutorizacao").GetString(), replay.GetProperty("codigoAutorizacao").GetString());
        Assert.Equal(pagamento.GetProperty("pagaEm").GetDateTimeOffset(), replay.GetProperty("pagaEm").GetDateTimeOffset());
        Assert.Equal(limite, await LimiteDisponivelAsync(client, cartao));

        var bandeira = (await GetOkAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}")).GetProperty("pagamento").GetProperty("bandeira");
        Assert.Equal(("001", "Visa"), (bandeira.GetProperty("codigo").GetString(), bandeira.GetProperty("nome").GetString()));
    }

    private static async Task AssertEstadoFinalAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);

        Assert.All(Tabelas, tabela => Assert.Equal(Schema, SchemaDaTabela(conexao, tabela)));
        Assert.Equal([("001", "Visa"), ("002", "Mastercard")], await BandeirasAsync(conexao));

        // Nenhuma chave estrangeira cruza schemas (FR-022).
        Assert.Equal(0, await ContarAsync(conexao, """
            SELECT count(*) FROM pg_constraint c
            JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
            JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
            WHERE c.contype = 'f' AND no.nspname <> nd.nspname
            """));

        // Imutabilidade com a função do módulo (FR-020); Transferências e Contas com as funções dos próprios schemas (FR-023).
        Assert.All(Triggers, trigger => Assert.Equal("cartoes.impedir_alteracao_de_registro_de_cartao", FuncaoDoTrigger(conexao, trigger)));
        Assert.Equal("transferencias.impedir_alteracao_de_transferencia", FuncaoDoTrigger(conexao, "tg_transferencias_imutavel"));
        Assert.Equal("contas.impedir_alteracao_de_lancamento", FuncaoDoTrigger(conexao, "tg_lancamentos_imutavel"));

        Assert.Equal(2, await ContarAsync(conexao, """
            SELECT count(*) FROM cartoes."__EFMigrationsHistory"
            WHERE "MigrationId" LIKE '%_LinhaDeBase' OR "MigrationId" LIKE '%_MoverParaSchemaCartoes'
            """));
    }

    /// <summary>
    /// Na versão da <c>main</c>: cartão, fatura, cobrança paga com autorização aprovada, compra e lançamento, e cobrança
    /// pendente com autorização recusada (sem cartão).
    /// </summary>
    private static async Task PopularAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await ExecutarAsync(conexao, """
            INSERT INTO cartoes (id, usuario_id, codigo_bandeira, nome_impresso, ultimos_digitos, validade_ano, validade_mes, variacao, impressao_digital, limite_total, limite_utilizado, criado_em)
            VALUES ('019a8f77-0000-7000-8000-0000000000c1', gen_random_uuid(), '001', 'LUCAS SILVA', '7899', 2031, 11, 0, 'impressao-migracao', 5000, 10, now());

            INSERT INTO faturas (id, cartao_id, competencia, inicio, fechamento, vencimento, total)
            VALUES ('019a8f77-0000-7000-8000-0000000000f1', '019a8f77-0000-7000-8000-0000000000c1', '2027-03-01', '2027-02-08', '2027-03-07', '2027-03-10', 10);

            INSERT INTO cobrancas (id, codigo, lojista_usuario_id, carteira_destino_id, valor, descricao, status, pagador_usuario_id, codigo_bandeira, ultimos_digitos_cartao, codigo_autorizacao, paga_em, criado_em)
            SELECT '019a8f77-0000-7000-8000-0000000000b1', 'VVVAAAA2', gen_random_uuid(), gen_random_uuid(), 10, 'Café', 'Paga', usuario_id, '001', '7899', 'ABC123', '2027-03-01T12:00:00Z', '2027-03-01T12:00:00Z' FROM cartoes;

            INSERT INTO cobrancas (id, codigo, lojista_usuario_id, carteira_destino_id, valor, descricao, status, ultima_recusa_motivo, ultima_recusa_em, criado_em)
            VALUES ('019a8f77-0000-7000-8000-0000000000b2', 'VVVAAAA3', gen_random_uuid(), gen_random_uuid(), 20, 'Pão', 'Pendente', 'CartaoNaoAutorizado', '2027-03-01T12:00:00Z', '2027-03-01T12:00:00Z');

            INSERT INTO autorizacoes_cartao (id, cobranca_id, pagador_usuario_id, cartao_id, codigo_bandeira, ultimos_digitos, valor, resultado, codigo_autorizacao, chave_idempotencia, criado_em)
            SELECT '019a8f77-0000-7000-8000-0000000000a1', '019a8f77-0000-7000-8000-0000000000b1', usuario_id, id, '001', '7899', 10, 'Aprovada', 'ABC123', gen_random_uuid(), '2027-03-01T12:00:00Z' FROM cartoes;

            INSERT INTO autorizacoes_cartao (id, cobranca_id, pagador_usuario_id, codigo_bandeira, ultimos_digitos, valor, resultado, motivo, chave_idempotencia, criado_em)
            VALUES ('019a8f77-0000-7000-8000-0000000000a2', '019a8f77-0000-7000-8000-0000000000b2', gen_random_uuid(), '001', '1111', 20, 'Recusada', 'CartaoNaoAutorizado', gen_random_uuid(), '2027-03-01T12:00:00Z');

            INSERT INTO compras_cartao (id, cartao_id, cobranca_id, autorizacao_id, fatura_id, estabelecimento, descricao, valor, data_compra, autorizada_em)
            VALUES ('019a8f77-0000-7000-8000-0000000000d1', '019a8f77-0000-7000-8000-0000000000c1', '019a8f77-0000-7000-8000-0000000000b1', '019a8f77-0000-7000-8000-0000000000a1', '019a8f77-0000-7000-8000-0000000000f1', 'Loja', 'Café', 10, '2027-03-01', '2027-03-01T12:00:00Z');

            INSERT INTO lancamentos_fatura (id, fatura_id, compra_id, estabelecimento, descricao, valor, data_compra, lancado_em)
            VALUES ('019a8f77-0000-7000-8000-0000000000e1', '019a8f77-0000-7000-8000-0000000000f1', '019a8f77-0000-7000-8000-0000000000d1', 'Loja', 'Café', 10, '2027-03-01', '2027-03-02T03:00:00Z');
            """);
    }

    /// <summary>Linhas das seis tabelas, como texto, a partir do schema onde estão.</summary>
    private static async Task<string> FotografarAsync(string connectionString, string schema)
    {
        await using var conexao = await AbrirAsync(connectionString);
        var linhas = new List<string>();
        foreach (var tabela in Tabelas)
        {
            await using var comando = new NpgsqlCommand($"SELECT '{tabela}: ' || t::text FROM {schema}.{tabela} t ORDER BY 1", conexao);
            await using var leitor = await comando.ExecuteReaderAsync(Ct);
            while (await leitor.ReadAsync(Ct))
            {
                linhas.Add(leitor.GetString(0));
            }
        }

        Assert.Equal(8, linhas.Count); // 2 autorizações, 2 bandeiras, 1 cartão, 1 compra, 1 fatura, 1 lançamento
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

    private static async Task<List<(string, string)>> BandeirasAsync(NpgsqlConnection conexao)
    {
        await using var comando = new NpgsqlCommand("SELECT codigo, nome FROM cartoes.bandeiras ORDER BY codigo", conexao);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        var bandeiras = new List<(string, string)>();
        while (await leitor.ReadAsync(Ct))
        {
            bandeiras.Add((leitor.GetString(0), leitor.GetString(1)));
        }

        return bandeiras;
    }

    private static async Task MigrarTudoAsync(string connectionString)
    {
        await MigrarNucleoAsync(connectionString, null);
        await MigrarAsync(new IdentidadeDbContext(Opcoes<IdentidadeDbContext>(connectionString, IdentidadeDbContext.Schema)));
        await MigrarAsync(new ContasDbContext(Opcoes<ContasDbContext>(connectionString, ContasDbContext.Schema)));
        await MigrarAsync(new TransferenciasDbContext(Opcoes<TransferenciasDbContext>(connectionString, TransferenciasDbContext.Schema)));
        await MigrarCartoesAsync(connectionString, null);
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

    private static async Task MigrarCartoesAsync(string connectionString, string? alvo)
    {
        await using var contexto = new CartoesDbContext(Opcoes<CartoesDbContext>(connectionString, Schema));
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    private static async Task<string> MigracaoDoNucleoAsync(string connectionString, string sufixo)
    {
        await using var contexto = new BankDbContext(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static async Task<string> MigracaoDeCartoesAsync(string connectionString, string sufixo)
    {
        await using var contexto = new CartoesDbContext(Opcoes<CartoesDbContext>(connectionString, Schema));
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static string? SchemaDaTabela(NpgsqlConnection conexao, string tabela)
    {
        using var comando = new NpgsqlCommand("SELECT table_schema FROM information_schema.tables WHERE table_name = @t AND table_schema IN ('public', 'cartoes')", conexao);
        comando.Parameters.AddWithValue("t", tabela);
        return (string?)comando.ExecuteScalar();
    }

    /// <summary>Função (com schema) do trigger ativo.</summary>
    private static string? FuncaoDoTrigger(NpgsqlConnection conexao, string trigger)
    {
        using var comando = new NpgsqlCommand("""
            SELECT n.nspname || '.' || p.proname FROM pg_trigger t
            JOIN pg_proc p ON p.oid = t.tgfoid JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE t.tgname = @t AND t.tgenabled = 'O'
            """, conexao);
        comando.Parameters.AddWithValue("t", trigger);
        return (string?)comando.ExecuteScalar();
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
