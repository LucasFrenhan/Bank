using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Bank.IntegrationTests;

/// <summary>
/// Origem do lançamento em fases, expandir e contrair (specs/019-modulo-contas, US4; FR-015 a FR-018, SC-006; research
/// R2 e R3): um banco com lançamentos dos cinco tipos passa pelas migrations uma a uma, e em cada fase a origem, as
/// linhas, os saldos, o extrato e o trigger de imutabilidade são conferidos. Cada teste usa um banco próprio no
/// contêiner compartilhado; os dados são gravados por SQL de teste, com as chaves estrangeiras desligadas só na conexão
/// de preparação (as linhas de transferência, fatura e recebível existem, mas sem cartão nem cobrança).
/// </summary>
public class MigracaoOrigemLancamentoTests
{
    private const string AntesDaFase1 = "20261128205710_RemoverDependenciasDeIdentidade";
    private const string Fase1 = "_AdicionarOrigemAosLancamentos";
    private const string Fase3 = "_DeixarDeExigirColunasAntigasDeOrigem";
    private const string Fase4 = "_RemoverColunasAntigasDeOrigem";

    private static readonly string[] ColunasAntigas = ["transferencia_id", "fatura_id", "recebivel_id"];

    private static readonly string[] ChavesEIndicesAntigos =
    [
        "fk_lancamentos_transferencias", "fk_lancamentos_faturas", "fk_lancamentos_recebiveis",
        "ix_lancamentos_transferencia_id", "ux_lancamentos_fatura_id", "ux_lancamentos_recebivel_id",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Fase1_PreencheAOrigemSemPerderNada()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarAsync(connectionString, AntesDaFase1);
        var dados = await PopularAsync(connectionString);
        var antes = await FotografarAsync(connectionString);

        await MigrarAsync(connectionString, await MigracaoAsync(connectionString, Fase1));

        await AssertOrigemAsync(connectionString, dados);
        Assert.Equal(antes, await FotografarAsync(connectionString));
        await AssertTriggerAtivoAsync(connectionString);

        await MigrarAsync(connectionString, AntesDaFase1);
        Assert.False(await ColunaExisteAsync(connectionString, "origem_id"));
        Assert.False(await ColunaExisteAsync(connectionString, "tipo_origem"));
        Assert.Equal(antes, await FotografarAsync(connectionString));
        await AssertTriggerAtivoAsync(connectionString);
    }

    [Fact]
    public async Task Fase3_DeixaDeExigirAsColunasAntigas()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarAsync(connectionString, AntesDaFase1);
        var dados = await PopularAsync(connectionString);
        var antes = await FotografarAsync(connectionString);
        var fase1 = await MigracaoAsync(connectionString, Fase1);

        await MigrarAsync(connectionString, await MigracaoAsync(connectionString, Fase3));

        await AssertOrigemAsync(connectionString, dados);
        Assert.Equal(antes, await FotografarAsync(connectionString));
        await AssertTriggerAtivoAsync(connectionString);
        Assert.False(await RestricaoExisteAsync(connectionString, "ck_lancamentos_origem_coerente"));
        Assert.True(await RestricaoExisteAsync(connectionString, "ck_lancamentos_origem"));
        Assert.True(await RestricaoExisteAsync(connectionString, "ck_lancamentos_tipo_origem"));

        // Um lançamento de uma transferência nova, gravado só com a origem, como o código grava desde a fase 3.
        var novo = Guid.CreateVersion7();
        var transferencia = Guid.CreateVersion7();
        await using (var conexao = await AbrirAsync(connectionString))
        {
            await ExecutarAsync(conexao, """
                INSERT INTO transferencias (id, chave_idempotencia, carteira_origem_id, carteira_destino_id, valor, status, criado_em)
                SELECT @transferencia, gen_random_uuid(), a.carteira_id, b.carteira_id, 0.01, 'Concluida', now()
                FROM lancamentos a, lancamentos b WHERE a.id = @aberturaA AND b.id = @aberturaB
                """, ("transferencia", transferencia), ("aberturaA", dados.AberturaA), ("aberturaB", dados.AberturaB));
            await ExecutarAsync(conexao, """
                INSERT INTO lancamentos (id, carteira_id, tipo, direcao, valor, tipo_origem, origem_id, descricao, criado_em)
                SELECT @id, carteira_id, 'Transferencia', 'Saida', 0.01, 'Transferencia', @transferencia, 'Fase 3', now()
                FROM lancamentos WHERE id = @abertura
                """, ("id", novo), ("transferencia", transferencia), ("abertura", dados.AberturaA));

            // A coerência continua garantida, agora pela origem.
            var incoerente = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(conexao, """
                INSERT INTO lancamentos (id, carteira_id, tipo, direcao, valor, criado_em)
                SELECT gen_random_uuid(), carteira_id, 'Transferencia', 'Saida', 0.01, now() FROM lancamentos WHERE id = @abertura
                """, ("abertura", dados.AberturaA)));
            Assert.Equal("ck_lancamentos_origem", incoerente.ConstraintName);
        }

        // O Down preenche a coluna antiga a partir da origem e recria a restrição antiga.
        await MigrarAsync(connectionString, fase1);
        Assert.True(await RestricaoExisteAsync(connectionString, "ck_lancamentos_origem_coerente"));
        await AssertTriggerAtivoAsync(connectionString);
        await using (var conexao = await AbrirAsync(connectionString))
        await using (var comando = new NpgsqlCommand("SELECT transferencia_id FROM lancamentos WHERE id = @id", conexao))
        {
            comando.Parameters.AddWithValue("id", novo);
            Assert.Equal(transferencia, (Guid?)await comando.ExecuteScalarAsync(Ct));
        }
    }

    [Fact]
    public async Task Fase4_RemoveColunasEChaves_EValidaAOrigem()
    {
        var connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarAsync(connectionString, AntesDaFase1);
        var dados = await PopularAsync(connectionString);
        var antes = await FotografarAsync(connectionString);
        var fase3 = await MigracaoAsync(connectionString, Fase3);

        await MigrarAsync(connectionString, await MigracaoAsync(connectionString, Fase4));

        await AssertOrigemAsync(connectionString, dados);
        Assert.Equal(antes, await FotografarAsync(connectionString));
        await AssertTriggerAtivoAsync(connectionString);
        foreach (var coluna in ColunasAntigas)
        {
            Assert.False(await ColunaExisteAsync(connectionString, coluna));
        }

        foreach (var restricao in ChavesEIndicesAntigos)
        {
            Assert.False(await RestricaoOuIndiceExisteAsync(connectionString, restricao), restricao);
        }

        foreach (var restricao in new[] { "ck_lancamentos_origem", "ck_lancamentos_tipo_origem", "ux_lancamentos_origem" })
        {
            Assert.True(await RestricaoOuIndiceExisteAsync(connectionString, restricao), restricao);
        }

        await using (var conexao = await AbrirAsync(connectionString))
        {
            var semOrigem = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(conexao, """
                INSERT INTO lancamentos (id, carteira_id, tipo, direcao, valor, criado_em)
                SELECT gen_random_uuid(), carteira_id, 'Transferencia', 'Saida', 0.01, now() FROM lancamentos WHERE id = @abertura
                """, ("abertura", dados.AberturaA)));
            Assert.Equal("ck_lancamentos_origem", semOrigem.ConstraintName);

            var tipoTrocado = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(conexao, """
                INSERT INTO lancamentos (id, carteira_id, tipo, direcao, valor, tipo_origem, origem_id, criado_em)
                SELECT gen_random_uuid(), carteira_id, 'PagamentoFatura', 'Saida', 0.01, 'Recebivel', @fatura, now() FROM lancamentos WHERE id = @abertura
                """, ("fatura", dados.FaturaId), ("abertura", dados.AberturaA)));
            Assert.Equal("ck_lancamentos_origem", tipoTrocado.ConstraintName);

            var segundaSaida = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(conexao, """
                INSERT INTO lancamentos (id, carteira_id, tipo, direcao, valor, tipo_origem, origem_id, criado_em)
                SELECT gen_random_uuid(), carteira_id, 'PagamentoFatura', 'Saida', 0.01, 'Fatura', @fatura, now() FROM lancamentos WHERE id = @abertura
                """, ("fatura", dados.FaturaId), ("abertura", dados.AberturaA)));
            Assert.Equal("ux_lancamentos_origem", segundaSaida.ConstraintName);
        }

        // O Down recria as colunas já preenchidas, as chaves e os índices antigos.
        await MigrarAsync(connectionString, fase3);
        foreach (var restricao in ChavesEIndicesAntigos)
        {
            Assert.True(await RestricaoOuIndiceExisteAsync(connectionString, restricao), restricao);
        }

        Assert.Equal(antes, await FotografarAsync(connectionString));
        await AssertTriggerAtivoAsync(connectionString);
        await using (var conexao = await AbrirAsync(connectionString))
        await using (var comando = new NpgsqlCommand(
            "SELECT count(*) FROM lancamentos WHERE tipo <> 'Abertura' AND origem_id IS DISTINCT FROM COALESCE(transferencia_id, fatura_id, recebivel_id)", conexao))
        {
            Assert.Equal(0L, (long)(await comando.ExecuteScalarAsync(Ct))!);
        }
    }

    /// <summary>Identificadores gravados por <see cref="PopularAsync"/>.</summary>
    internal sealed record Dados(
        Guid AberturaA, Guid AberturaB, Guid SaidaTransferencia, Guid EntradaTransferencia, Guid PagamentoFatura, Guid Liquidacao,
        Guid Antecipacao, Guid TransferenciaId, Guid FaturaId, Guid RecebivelLiquidadoId, Guid RecebivelAntecipadoId);

    internal static async Task MigrarAsync(string connectionString, string? alvo)
    {
        await using var contexto = CriarContexto(connectionString);
        await contexto.GetService<IMigrator>().MigrateAsync(alvo, Ct);
    }

    /// <summary>Identificador completo da migration do núcleo antigo que termina com o sufixo (sem depender do timestamp).</summary>
    internal static async Task<string> MigracaoAsync(string connectionString, string sufixo)
    {
        await using var contexto = CriarContexto(connectionString);
        return contexto.Database.GetMigrations().Single(m => m.EndsWith(sufixo, StringComparison.Ordinal));
    }

    /// <summary>
    /// Duas carteiras com abertura, uma transferência entre elas, um pagamento de fatura, uma liquidação e uma antecipação,
    /// com saldos coerentes com o razão (A = 10 − 3 − 2 = 5; B = 10 + 3 + 5 + 4 = 22).
    /// </summary>
    internal static async Task<Dados> PopularAsync(string connectionString)
    {
        var agora = DateTimeOffset.UtcNow;
        Guid Novo(int segundos) => Guid.CreateVersion7(agora.AddSeconds(segundos));

        var (carteiraA, carteiraB) = (Novo(0), Novo(1));
        var dados = new Dados(
            AberturaA: Novo(2), AberturaB: Novo(3), SaidaTransferencia: Novo(4), EntradaTransferencia: Novo(5), PagamentoFatura: Novo(6),
            Liquidacao: Novo(7), Antecipacao: Novo(8), TransferenciaId: Novo(9), FaturaId: Novo(10), RecebivelLiquidadoId: Novo(11),
            RecebivelAntecipadoId: Novo(12));

        await using var conexao = await AbrirAsync(connectionString);
        await ExecutarAsync(conexao, "SET session_replication_role = replica");

        foreach (var (id, saldo, numero) in new[] { (carteiraA, 5m, Random.Shared.Next(1, 99_999_999)), (carteiraB, 22m, Random.Shared.Next(1, 99_999_999)) })
        {
            var numeroConta = numero.ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
            await ExecutarAsync(conexao, """
                INSERT INTO carteiras (id, usuario_id, saldo, moeda, atualizado_em, codigo_banco, agencia, numero_conta, digito_conta, tipo_conta_bancaria)
                VALUES (@id, @usuario, @saldo, 'BRL', @agora, '001', '0001', @numero, calcular_digito_conta('0001', @numero), 'conta_corrente')
                """, ("id", id), ("usuario", Guid.CreateVersion7()), ("saldo", saldo), ("agora", agora), ("numero", numeroConta));
        }

        await ExecutarAsync(conexao, """
            INSERT INTO transferencias (id, chave_idempotencia, carteira_origem_id, carteira_destino_id, valor, descricao, status, criado_em)
            VALUES (@id, @chave, @origem, @destino, 3.00, 'Aluguel', 'Concluida', @agora)
            """, ("id", dados.TransferenciaId), ("chave", Guid.CreateVersion7()), ("origem", carteiraA), ("destino", carteiraB), ("agora", agora));
        await ExecutarAsync(conexao, """
            INSERT INTO faturas (id, cartao_id, competencia, inicio, fechamento, vencimento, total, liberada_em, paga_em,
                                 taxa_juros_mensal, dias_atraso, juros, valor_pago, chave_idempotencia)
            VALUES (@id, @cartao, DATE '2026-10-01', DATE '2026-09-25', DATE '2026-10-25', DATE '2026-11-05', 2.00, @agora, @agora,
                    2.00, 0, 0.00, 2.00, @chave)
            """, ("id", dados.FaturaId), ("cartao", Guid.CreateVersion7()), ("agora", agora), ("chave", Guid.CreateVersion7()));
        await ExecutarAsync(conexao, """
            INSERT INTO recebiveis (id, cobranca_id, lojista_usuario_id, carteira_id, valor_bruto, taxa, valor_liquido, data_prevista,
                                    situacao, recebido_em, chave_idempotencia, criado_em)
            VALUES (@liquidado, @cobranca1, @lojista, @carteira, 5.00, 0.00, 5.00, DATE '2026-11-01', 'Liquidado', @agora, NULL, @agora),
                   (@antecipado, @cobranca2, @lojista, @carteira, 5.00, 1.00, 4.00, DATE '2026-12-01', 'Antecipado', @agora, @chave, @agora)
            """,
            ("liquidado", dados.RecebivelLiquidadoId), ("antecipado", dados.RecebivelAntecipadoId), ("cobranca1", Guid.CreateVersion7()),
            ("cobranca2", Guid.CreateVersion7()), ("lojista", Guid.CreateVersion7()), ("carteira", carteiraB), ("agora", agora),
            ("chave", Guid.CreateVersion7()));

        var lancamentos = new (Guid Id, Guid Carteira, string Tipo, string Direcao, decimal Valor, string Coluna, Guid? Origem, string Descricao)[]
        {
            (dados.AberturaA, carteiraA, "Abertura", "Entrada", 10m, "transferencia_id", null, "Saldo inicial de demonstração"),
            (dados.AberturaB, carteiraB, "Abertura", "Entrada", 10m, "transferencia_id", null, "Saldo inicial de demonstração"),
            (dados.SaidaTransferencia, carteiraA, "Transferencia", "Saida", 3m, "transferencia_id", dados.TransferenciaId, "Aluguel"),
            (dados.EntradaTransferencia, carteiraB, "Transferencia", "Entrada", 3m, "transferencia_id", dados.TransferenciaId, "Aluguel"),
            (dados.PagamentoFatura, carteiraA, "PagamentoFatura", "Saida", 2m, "fatura_id", dados.FaturaId, "Pagamento da fatura 10/2026"),
            (dados.Liquidacao, carteiraB, "LiquidacaoRecebivel", "Entrada", 5m, "recebivel_id", dados.RecebivelLiquidadoId, "Recebimento: Café"),
            (dados.Antecipacao, carteiraB, "AntecipacaoRecebivel", "Entrada", 4m, "recebivel_id", dados.RecebivelAntecipadoId, "Antecipação: Café"),
        };
        for (var i = 0; i < lancamentos.Length; i++)
        {
            var l = lancamentos[i];
            await ExecutarAsync(conexao, $"""
                INSERT INTO lancamentos (id, carteira_id, tipo, direcao, valor, {l.Coluna}, descricao, criado_em)
                VALUES (@id, @carteira, @tipo, @direcao, @valor, @origem, @descricao, @criado)
                """,
                ("id", l.Id), ("carteira", l.Carteira), ("tipo", l.Tipo), ("direcao", l.Direcao), ("valor", l.Valor),
                ("origem", (object?)l.Origem ?? DBNull.Value), ("descricao", l.Descricao), ("criado", agora.AddSeconds(i)));
        }

        return dados;
    }

    /// <summary>
    /// Conteúdo que nenhuma fase pode mudar: as colunas comuns de cada lançamento, o saldo de cada carteira pelo razão e o
    /// extrato (ordem de leitura) de cada carteira.
    /// </summary>
    internal static async Task<string> FotografarAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);
        var partes = new List<string>();
        await LerAsync("SELECT concat_ws('|', id, carteira_id, tipo, direcao, valor, descricao, criado_em) FROM lancamentos ORDER BY id", "lancamento");
        await LerAsync("SELECT concat_ws('|', carteira_id, sum(CASE direcao WHEN 'Entrada' THEN valor ELSE -valor END)) FROM lancamentos GROUP BY carteira_id ORDER BY carteira_id", "saldo");
        await LerAsync("SELECT concat_ws('|', carteira_id, string_agg(id::text, ',' ORDER BY criado_em DESC, id DESC)) FROM lancamentos GROUP BY carteira_id ORDER BY carteira_id", "extrato");

        Assert.Equal(7 + 2 + 2, partes.Count);
        return string.Join('\n', partes);

        async Task LerAsync(string sql, string rotulo)
        {
            await using var comando = new NpgsqlCommand(sql, conexao);
            await using var leitor = await comando.ExecuteReaderAsync(Ct);
            while (await leitor.ReadAsync(Ct))
            {
                partes.Add($"{rotulo}: {leitor.GetString(0)}");
            }
        }
    }

    /// <summary>Tabela "Preenchimento da origem" do data-model: abertura sem origem; os demais com o tipo e o id da operação.</summary>
    internal static async Task AssertOrigemAsync(string connectionString, Dados dados)
    {
        var esperado = new Dictionary<Guid, (string? Tipo, Guid? Id)>
        {
            [dados.AberturaA] = (null, null),
            [dados.AberturaB] = (null, null),
            [dados.SaidaTransferencia] = ("Transferencia", dados.TransferenciaId),
            [dados.EntradaTransferencia] = ("Transferencia", dados.TransferenciaId),
            [dados.PagamentoFatura] = ("Fatura", dados.FaturaId),
            [dados.Liquidacao] = ("Recebivel", dados.RecebivelLiquidadoId),
            [dados.Antecipacao] = ("Recebivel", dados.RecebivelAntecipadoId),
        };

        await using var conexao = await AbrirAsync(connectionString);
        await using var comando = new NpgsqlCommand("SELECT id, tipo_origem, origem_id FROM lancamentos", conexao);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        var atual = new Dictionary<Guid, (string? Tipo, Guid? Id)>();
        while (await leitor.ReadAsync(Ct))
        {
            atual[leitor.GetGuid(0)] = (leitor.IsDBNull(1) ? null : leitor.GetString(1), leitor.IsDBNull(2) ? null : leitor.GetGuid(2));
        }

        Assert.Equal(esperado.OrderBy(p => p.Key), atual.OrderBy(p => p.Key));
    }

    internal static async Task AssertTriggerAtivoAsync(string connectionString)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await using var comando = new NpgsqlCommand("SELECT tgenabled::text FROM pg_trigger WHERE tgname = 'tg_lancamentos_imutavel'", conexao);
        Assert.Equal("O", (string?)await comando.ExecuteScalarAsync(Ct));
    }

    internal static async Task<bool> RestricaoExisteAsync(string connectionString, string nome)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await using var comando = new NpgsqlCommand("SELECT count(*) FROM pg_constraint WHERE conname = @nome", conexao);
        comando.Parameters.AddWithValue("nome", nome);
        return (long)(await comando.ExecuteScalarAsync(Ct))! > 0;
    }

    internal static async Task<bool> RestricaoOuIndiceExisteAsync(string connectionString, string nome)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await using var comando = new NpgsqlCommand(
            "SELECT (SELECT count(*) FROM pg_constraint WHERE conname = @nome) + (SELECT count(*) FROM pg_indexes WHERE indexname = @nome)", conexao);
        comando.Parameters.AddWithValue("nome", nome);
        return (long)(await comando.ExecuteScalarAsync(Ct))! > 0;
    }

    internal static async Task<bool> ColunaExisteAsync(string connectionString, string coluna)
    {
        await using var conexao = await AbrirAsync(connectionString);
        await using var comando = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'lancamentos' AND column_name = @coluna", conexao);
        comando.Parameters.AddWithValue("coluna", coluna);
        return (long)(await comando.ExecuteScalarAsync(Ct))! > 0;
    }

    internal static async Task ExecutarAsync(NpgsqlConnection conexao, string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        await comando.ExecuteNonQueryAsync(Ct);
    }

    internal static async Task<NpgsqlConnection> AbrirAsync(string connectionString)
    {
        var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync(Ct);
        return conexao;
    }

    private static BankDbContext CriarContexto(string connectionString) =>
        new(new DbContextOptionsBuilder<BankDbContext>().UseNpgsql(connectionString).Options);
}
