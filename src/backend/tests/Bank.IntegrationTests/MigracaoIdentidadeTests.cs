using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Bank.IntegrationTests;

/// <summary>
/// Dados de Identidade no schema próprio (specs/018-modulo-identidade, US4; FR-016 a FR-019, SC-005, SC-006;
/// research R11): banco populado na versão da main e banco vazio. Cada teste usa um banco próprio no contêiner
/// compartilhado; os dados são gravados por SQL de teste (isento da regra de arquivos .sql — constituição v1.1.0).
/// </summary>
public class MigracaoIdentidadeTests
{
    private const string AntesDosDadosBancarios = "20261123141050_AdicionarNotificacoesAuditoria";
    private const string MainAnterior = "20261127150739_AdicionarSessoes";
    private const string LinhaDeBase = "20261128205743_LinhaDeBase";

    private static readonly string[] TabelasDeIdentidade = ["credenciais_renovacao", "sessoes", "usuarios"];

    private static readonly string[] ChavesRemovidas =
    [
        "fk_autorizacoes_cartao_usuarios", "fk_carteiras_usuarios", "fk_cartoes_usuarios", "fk_cobrancas_usuarios_lojista",
        "fk_cobrancas_usuarios_pagador", "fk_notificacoes_auditoria_usuarios_usuario_destino_id", "fk_recebiveis_usuarios",
    ];

    private static readonly string[] IndicesDasColunasDeUsuario =
    [
        "ux_carteiras_usuario_id", "ux_cartoes_usuario_id", "ix_cobrancas_lojista", "ix_cobrancas_pagador_usuario_id",
        "ux_autorizacoes_cartao_chave", "ix_notificacoes_auditoria_usuario_destino_id", "ix_recebiveis_lojista",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BancoPopulado_MoveAsTabelasComTodasAsLinhas_SemChaveEntreSchemas()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarNucleoAsync(connectionString, AntesDosDadosBancarios);
        var usuarios = await PopularAsync(connectionString);
        await MigrarNucleoAsync(connectionString, MainAnterior);
        await PopularSessaoAsync(connectionString, usuarios[0]);
        var antes = await FotografarAsync(connectionString, "public");

        await MigrarNucleoAsync(connectionString, null);
        await MigrarIdentidadeAsync(connectionString, null);

        Assert.Equal(antes, await FotografarAsync(connectionString, IdentidadeDbContext.Schema));
        await AssertEstadoFinalAsync(connectionString);
    }

    [Fact]
    public async Task BancoVazio_CriaTudoNoSchemaCerto()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();

        await MigrarNucleoAsync(connectionString, null);
        await MigrarIdentidadeAsync(connectionString, null);

        await AssertEstadoFinalAsync(connectionString);
    }

    [Fact]
    public async Task Down_DevolveAsTabelasEAsChaves()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarNucleoAsync(connectionString, null);
        await MigrarIdentidadeAsync(connectionString, null);

        await MigrarIdentidadeAsync(connectionString, LinhaDeBase);
        await MigrarNucleoAsync(connectionString, MainAnterior);

        await using var conexao = await AbrirAsync(connectionString);
        foreach (var tabela in TabelasDeIdentidade)
        {
            Assert.Equal("public", await SchemaDaTabelaAsync(conexao, tabela));
        }

        Assert.Equal(ChavesRemovidas.Length, await ContarAsync(conexao,
            "SELECT count(*) FROM pg_constraint WHERE contype = 'f' AND conname = ANY(@nomes)", ("nomes", ChavesRemovidas)));
    }

    private static async Task AssertEstadoFinalAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);

        foreach (var tabela in TabelasDeIdentidade)
        {
            Assert.Equal(IdentidadeDbContext.Schema, await SchemaDaTabelaAsync(conexao, tabela));
        }

        Assert.Equal(0, await ContarAsync(conexao, """
            SELECT count(*) FROM pg_constraint c
            JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
            JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
            WHERE c.contype = 'f' AND no.nspname <> nd.nspname
            """));
        Assert.Equal(0, await ContarAsync(conexao,
            "SELECT count(*) FROM pg_constraint WHERE contype = 'f' AND conname = ANY(@nomes)", ("nomes", ChavesRemovidas)));
        Assert.Equal(IndicesDasColunasDeUsuario.Length, await ContarAsync(conexao,
            "SELECT count(*) FROM pg_indexes WHERE schemaname = 'public' AND indexname = ANY(@nomes)", ("nomes", IndicesDasColunasDeUsuario)));
        Assert.Equal(1, await ContarAsync(conexao, """
            SELECT count(*) FROM pg_constraint c JOIN pg_namespace n ON n.oid = c.connamespace
            WHERE c.conname = 'fk_sessoes_usuarios' AND n.nspname = 'identidade'
            """));
        Assert.Equal(2, await ContarAsync(conexao, """
            SELECT count(*) FROM identidade."__EFMigrationsHistory"
            WHERE "MigrationId" LIKE '%_LinhaDeBase' OR "MigrationId" LIKE '%_MoverParaSchemaIdentidade'
            """));
    }

    private static async Task MigrarNucleoAsync(string connectionString, string? alvo)
    {
        await using var contexto = new BankDbContext(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    private static async Task MigrarIdentidadeAsync(string connectionString, string? alvo)
    {
        await using var contexto = new IdentidadeDbContext(new DbContextOptionsBuilder<IdentidadeDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", IdentidadeDbContext.Schema))
            .Options);
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    /// <summary>Dois titulares com carteira e uma notificação, no esquema anterior aos dados bancários.</summary>
    private static async Task<List<Guid>> PopularAsync(string connectionString)
    {
        var agora = DateTimeOffset.UtcNow;
        var usuarios = new List<Guid>();
        await using var conexao = await AbrirAsync(connectionString);
        for (var i = 0; i < 2; i++)
        {
            var usuarioId = Guid.CreateVersion7(agora.AddSeconds(i));
            usuarios.Add(usuarioId);
            await ExecutarAsync(conexao,
                "INSERT INTO usuarios (id, nome_completo, email, documento, tipo_conta, senha_hash, criado_em) VALUES (@id, 'Conta Antiga', @email, @documento, 'PessoaFisica', 'hash', @agora)",
                ("id", usuarioId), ("email", Dados.Email()), ("documento", Dados.Cpf()), ("agora", agora));
            await ExecutarAsync(conexao,
                "INSERT INTO carteiras (id, usuario_id, saldo, moeda, atualizado_em) VALUES (@id, @usuario, 10.00, 'BRL', @agora)",
                ("id", Guid.CreateVersion7(agora.AddSeconds(i))), ("usuario", usuarioId), ("agora", agora));
        }

        await ExecutarAsync(conexao,
            "INSERT INTO notificacoes_auditoria (id, evento_id, usuario_destino_id, tipo, canal, mensagem, criado_em) VALUES (@id, @evento, @usuario, 'aviso_credito', 'simulado', 'Você recebeu R$ 1,00.', @agora)",
            ("id", Guid.CreateVersion7(agora)), ("evento", Guid.CreateVersion7(agora)), ("usuario", usuarios[1]), ("agora", agora));

        return usuarios;
    }

    private static async Task PopularSessaoAsync(string connectionString, Guid usuarioId)
    {
        var agora = DateTimeOffset.UtcNow;
        var sessaoId = Guid.CreateVersion7(agora);
        await using var conexao = await AbrirAsync(connectionString);
        await ExecutarAsync(conexao,
            "INSERT INTO sessoes (id, usuario_id, iniciada_em, ultima_renovacao_em, expira_em) VALUES (@id, @usuario, @agora, @agora, @expira)",
            ("id", sessaoId), ("usuario", usuarioId), ("agora", agora), ("expira", agora.AddHours(8)));
        await ExecutarAsync(conexao,
            "INSERT INTO credenciais_renovacao (id, sessao_id, hash, emitida_em, expira_em) VALUES (@id, @sessao, @hash, @agora, @expira)",
            ("id", Guid.CreateVersion7(agora)), ("sessao", sessaoId), ("hash", new byte[32]), ("agora", agora), ("expira", agora.AddMinutes(15)));
    }

    /// <summary>Linhas das três tabelas de Identidade, como texto, a partir do schema onde estão.</summary>
    private static async Task<string> FotografarAsync(string connectionString, string schema)
    {
        await using var conexao = await AbrirAsync(connectionString);
        var partes = new List<string>();
        foreach (var tabela in TabelasDeIdentidade)
        {
            await using var comando = new NpgsqlCommand($"SELECT t::text FROM {schema}.{tabela} t ORDER BY id", conexao);
            await using var leitor = await comando.ExecuteReaderAsync(Ct);
            while (await leitor.ReadAsync(Ct))
            {
                partes.Add($"{tabela}: {leitor.GetString(0)}");
            }
        }

        Assert.Equal(4, partes.Count); // 2 usuários, 1 sessão e 1 credencial
        return string.Join('\n', partes);
    }

    private static async Task<string?> SchemaDaTabelaAsync(NpgsqlConnection conexao, string tabela)
    {
        await using var comando = new NpgsqlCommand("SELECT table_schema FROM information_schema.tables WHERE table_name = @t", conexao);
        comando.Parameters.AddWithValue("t", tabela);
        return (string?)await comando.ExecuteScalarAsync(Ct);
    }

    private static async Task<long> ContarAsync(NpgsqlConnection conexao, string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        return (long)(await comando.ExecuteScalarAsync(Ct))!;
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
