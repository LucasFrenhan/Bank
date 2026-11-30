using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Cobrancas.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;
using Bank.Modulos.Notificacoes.Infrastructure.Persistencia;
using Bank.Modulos.Transferencias.Infrastructure.Persistencia;
using Bank.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Bank.IntegrationTests;

/// <summary>
/// Dados de Notificações no schema próprio (specs/023-modulo-notificacoes, US4; FR-013 a FR-017, SC-006; research R12):
/// banco populado na versão da <c>main</c> (anterior a RemoverNotificacoesDoNucleo), banco vazio, volta ao schema
/// public e reenvio de um evento processado antes da migração. Os migradores rodam na ordem dos serviços hospedados
/// (research R10): o núcleo antigo, os outros módulos e por fim Notificações. Os testes só de migração usam um banco
/// próprio no contêiner compartilhado.
/// </summary>
public class MigracaoNotificacoesTests(AmbienteMensageria ambiente) : IClassFixture<AmbienteMensageria>
{
    private const string AntesDaExtracao = "_RemoverCobrancasDoNucleo";
    private const string LinhaDeBase = "_LinhaDeBase";
    private const string Tabela = "notificacoes_auditoria";
    private const string Schema = NotificacoesDbContext.Schema;

    private static readonly string[] Restricoes =
        ["ck_notificacoes_auditoria_canal", "ck_notificacoes_auditoria_tipo", "pk_notificacoes_auditoria"];

    private static readonly string[] Indices =
        ["ix_notificacoes_auditoria_usuario_destino_id", "pk_notificacoes_auditoria", "ux_notificacoes_auditoria_evento_tipo"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BancoPopulado_MoveATabela_SemPerderNada()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarAteAMainAsync(connectionString);
        await PopularAsync(connectionString);
        var linhas = await FotografarAsync(connectionString, "public");
        Assert.Equal(Restricoes, await NomesAsync(connectionString, "public", RestricoesSql));
        Assert.Equal(Indices, await NomesAsync(connectionString, "public", IndicesSql));

        await MigrarTudoAsync(connectionString);

        Assert.Equal(linhas, await FotografarAsync(connectionString, Schema));
        Assert.Equal(Restricoes, await NomesAsync(connectionString, Schema, RestricoesSql));
        Assert.Equal(Indices, await NomesAsync(connectionString, Schema, IndicesSql));
        await AssertEstadoFinalAsync(connectionString);

        // A segunda camada de idempotência enxerga as notificações já gravadas, agora no schema do módulo (SC-006).
        await using var contexto = new NotificacoesDbContext(Opcoes<NotificacoesDbContext>(connectionString, Schema));
        var repositorio = new NotificacoesAuditoriaRepositorio(contexto);
        Assert.True(await repositorio.ExistemParaEventoAsync(EventoId.De(EventoTransferencia), Ct));
        Assert.True(await repositorio.ExistemParaEventoAsync(EventoId.De(EventoCobranca), Ct));
    }

    [Fact]
    public async Task BancoVazio_CriaTudoNoSchemaCerto()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();

        await MigrarTudoAsync(connectionString);

        await AssertEstadoFinalAsync(connectionString);
    }

    [Fact]
    public async Task Down_DevolveATabelaAoSchemaPublic()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarTudoAsync(connectionString);

        await MigrarNotificacoesAsync(connectionString, await MigracaoDeNotificacoesAsync(connectionString, LinhaDeBase));

        await using var conexao = await AbrirAsync(connectionString);
        Assert.Equal("public", SchemaDaTabela(conexao));
        Assert.Equal(Restricoes, await NomesAsync(connectionString, "public", RestricoesSql));
        Assert.Equal(Indices, await NomesAsync(connectionString, "public", IndicesSql));
    }

    /// <summary>
    /// Evento processado antes da migração e reenviado depois dela: descartado como duplicado, sem notificação nova
    /// (SC-006). As duas notificações gravadas antes continuam lá.
    /// </summary>
    [Fact]
    public async Task EventoProcessadoAntesDaMigracao_ReenviadoDepois_SemNotificacaoNova()
    {
        var worker = ambiente.Worker;
        await worker.IniciarProntoAsync();
        var eventoId = Guid.CreateVersion7();
        var (pagador, recebedor) = await UsuariosDeTeste.CriarParAsync(ambiente.Api);
        var corpo = ConsumoIdempotenteTests.Payload(eventoId, pagador, recebedor);

        var (conexao, canal) = await worker.AbrirCanalAsync(Ct);
        await using (conexao)
        await using (canal)
        {
            await BankWorkerFactory.PublicarAsync(canal, corpo, eventoId.ToString(), cancellationToken: Ct);
            Assert.True(await BankWorkerFactory.AguardarAsync(async () => await ContarNotificacoesAsync(eventoId) == 2), "As notificações não foram gravadas.");

            // Volta ao estado anterior (tabela em public) e migra de novo, com as notificações já gravadas.
            var connectionString = ambiente.Api.ConnectionString;
            await MigrarNotificacoesAsync(connectionString, await MigracaoDeNotificacoesAsync(connectionString, LinhaDeBase));
            await MigrarNotificacoesAsync(connectionString, null);

            var duplicadosAntes = Duplicados(worker);
            await BankWorkerFactory.PublicarAsync(canal, corpo, eventoId.ToString(), cancellationToken: Ct);
            Assert.True(await BankWorkerFactory.AguardarAsync(() => Duplicados(worker) - duplicadosAntes >= 1), "O reenvio não foi descartado como duplicado.");
        }

        Assert.Equal(2, await ContarNotificacoesAsync(eventoId));
        Assert.Equal(2, worker.TextosDosLogs().Count(t =>
            t.Contains($"EventoId={eventoId}", StringComparison.Ordinal) && t.Contains("Notificação de transferência", StringComparison.Ordinal)));
    }

    private async Task<int> ContarNotificacoesAsync(Guid eventoId)
    {
        await using var contexto = ambiente.Api.CriarContextoNotificacoes();
        return await contexto.NotificacoesAuditoria.CountAsync(n => n.EventoId == EventoId.De(eventoId), Ct);
    }

    private static double Duplicados(BankWorkerFactory worker) =>
        worker.Medicoes.Count(m => m.Nome == "banco.eventos.processados" && m.Tags["status"] == "duplicado");

    private static async Task AssertEstadoFinalAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);

        Assert.Equal(Schema, SchemaDaTabela(conexao));
        Assert.Equal(0, await ContarAsync(conexao, $"SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = '{Tabela}'"));
        Assert.Equal(Restricoes, await NomesAsync(connectionString, Schema, RestricoesSql));
        Assert.Equal(Indices, await NomesAsync(connectionString, Schema, IndicesSql));

        // Nenhuma chave estrangeira toca notificacoes.* (FR-015).
        Assert.Equal(0, await ContarAsync(conexao, """
            SELECT count(*) FROM pg_constraint c
            JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
            JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
            WHERE c.contype = 'f' AND (no.nspname = 'notificacoes' OR nd.nspname = 'notificacoes')
            """));

        Assert.Equal(2, await ContarAsync(conexao, """
            SELECT count(*) FROM notificacoes."__EFMigrationsHistory"
            WHERE "MigrationId" LIKE '%_LinhaDeBase' OR "MigrationId" LIKE '%_MoverParaSchemaNotificacoes'
            """));

        // Em public, só o que é do núcleo antigo: outbox e eventos processados (FR-017).
        Assert.Equal(["eventos_processados", "outbox_eventos"], await TextosAsync(conexao, """
            SELECT table_name::text FROM information_schema.tables
            WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> '__EFMigrationsHistory' ORDER BY 1
            """));
    }

    private static readonly Guid EventoTransferencia = Guid.Parse("019a8f77-0000-7000-8000-0000000002e1");
    private static readonly Guid EventoCobranca = Guid.Parse("019a8f77-0000-7000-8000-0000000002e2");

    /// <summary>
    /// Na versão da <c>main</c>: as quatro notificações de uma transferência e de uma cobrança paga, com os eventos já
    /// processados pelos dois consumidores.
    /// </summary>
    private static async Task PopularAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await ExecutarAsync(conexao, $"""
            INSERT INTO notificacoes_auditoria (id, evento_id, usuario_destino_id, tipo, canal, mensagem, criado_em) VALUES
            ('019a8f77-0000-7000-8000-0000000002f1', '{EventoTransferencia}', '019a8f77-0000-7000-8000-000000000201', 'comprovante_envio', 'simulado', 'Você enviou R$ 10,00 para Maria.', '2027-03-01T12:00:00Z'),
            ('019a8f77-0000-7000-8000-0000000002f2', '{EventoTransferencia}', '019a8f77-0000-7000-8000-000000000202', 'aviso_credito', 'simulado', 'Você recebeu R$ 10,00 de João.', '2027-03-01T12:00:00Z'),
            ('019a8f77-0000-7000-8000-0000000002f3', '{EventoCobranca}', '019a8f77-0000-7000-8000-000000000201', 'comprovante_cobranca', 'simulado', 'Você pagou R$ 20,00 para Loja no cartão de crédito.', '2027-03-01T13:00:00Z'),
            ('019a8f77-0000-7000-8000-0000000002f4', '{EventoCobranca}', '019a8f77-0000-7000-8000-000000000203', 'cobranca_paga', 'simulado', 'A sua cobrança de R$ 20,00 foi paga.', '2027-03-01T13:00:00Z');

            INSERT INTO eventos_processados (evento_id, nome_consumidor, processado_em) VALUES
            ('{EventoTransferencia}', 'notificacoes-transferencias', '2027-03-01T12:00:00Z'),
            ('{EventoCobranca}', 'notificacoes-cobrancas', '2027-03-01T13:00:00Z');
            """);
    }

    /// <summary>Linhas da tabela, como texto, a partir do schema onde está.</summary>
    private static async Task<string> FotografarAsync(string connectionString, string schema)
    {
        await using var conexao = await AbrirAsync(connectionString);
        var linhas = await TextosAsync(conexao, $"SELECT t::text FROM {schema}.{Tabela} t ORDER BY 1");

        Assert.Equal(4, linhas.Count);
        return string.Join('\n', linhas);
    }

    private const string RestricoesSql = """
        SELECT c.conname::text FROM pg_constraint c
        JOIN pg_class t ON t.oid = c.conrelid JOIN pg_namespace n ON n.oid = t.relnamespace
        WHERE n.nspname = @schema AND t.relname = @tabela AND c.contype <> 'n' ORDER BY 1 -- sem os NOT NULL (PostgreSQL 18)
        """;

    private const string IndicesSql = "SELECT indexname::text FROM pg_indexes WHERE schemaname = @schema AND tablename = @tabela ORDER BY 1";

    private static async Task<string[]> NomesAsync(string connectionString, string schema, string sql)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await using var comando = new NpgsqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("schema", schema);
        comando.Parameters.AddWithValue("tabela", Tabela);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        var nomes = new List<string>();
        while (await leitor.ReadAsync(Ct))
        {
            nomes.Add(leitor.GetString(0));
        }

        return [.. nomes];
    }

    /// <summary>Versão da <c>main</c>: núcleo até RemoverCobrancasDoNucleo e os outros módulos completos.</summary>
    private static async Task MigrarAteAMainAsync(string connectionString)
    {
        await MigrarNucleoAsync(connectionString, await MigracaoDoNucleoAsync(connectionString, AntesDaExtracao));
        await MigrarOutrosModulosAsync(connectionString);
    }

    private static async Task MigrarTudoAsync(string connectionString)
    {
        await MigrarNucleoAsync(connectionString, null);
        await MigrarOutrosModulosAsync(connectionString);
        await MigrarNotificacoesAsync(connectionString, null);
    }

    private static async Task MigrarOutrosModulosAsync(string connectionString)
    {
        await MigrarAsync(new IdentidadeDbContext(Opcoes<IdentidadeDbContext>(connectionString, IdentidadeDbContext.Schema)));
        await MigrarAsync(new ContasDbContext(Opcoes<ContasDbContext>(connectionString, ContasDbContext.Schema)));
        await MigrarAsync(new TransferenciasDbContext(Opcoes<TransferenciasDbContext>(connectionString, TransferenciasDbContext.Schema)));
        await MigrarAsync(new CartoesDbContext(Opcoes<CartoesDbContext>(connectionString, CartoesDbContext.Schema)));
        await MigrarAsync(new CobrancasDbContext(Opcoes<CobrancasDbContext>(connectionString, CobrancasDbContext.Schema)));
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

    private static async Task MigrarNotificacoesAsync(string connectionString, string? alvo)
    {
        await using var contexto = new NotificacoesDbContext(Opcoes<NotificacoesDbContext>(connectionString, Schema));
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    private static async Task<string> MigracaoDoNucleoAsync(string connectionString, string sufixo)
    {
        await using var contexto = new BankDbContext(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static async Task<string> MigracaoDeNotificacoesAsync(string connectionString, string sufixo)
    {
        await using var contexto = new NotificacoesDbContext(Opcoes<NotificacoesDbContext>(connectionString, Schema));
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    private static string? SchemaDaTabela(NpgsqlConnection conexao)
    {
        using var comando = new NpgsqlCommand("SELECT table_schema FROM information_schema.tables WHERE table_name = @t AND table_schema IN ('public', 'notificacoes')", conexao);
        comando.Parameters.AddWithValue("t", Tabela);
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
