using Bank.IntegrationTests.Migracao;
using static Bank.IntegrationTests.Migracao.MigracoesDeTeste;

namespace Bank.IntegrationTests;

/// <summary>
/// Migrations sem o núcleo antigo (specs/024-remover-nucleo-antigo, US3, FR-011 a FR-015, FR-020a; research R6 a R9;
/// contracts/migracoes-na-inicializacao.md): banco vazio, banco na versão da main (script congelado
/// <c>Migracao/BancoNaMain.sql</c>), banco desatualizado, estrutura igual nos dois caminhos e segunda inicialização.
/// Cada teste usa um banco próprio.
/// </summary>
public class MigracaoBancoTests
{
    private static readonly Guid UsuarioPf = Guid.Parse("01938a00-0000-7000-8000-000000000001");
    private static readonly Guid UsuarioPj = Guid.Parse("01938a00-0000-7000-8000-000000000002");
    private static readonly Guid CarteiraPf = Guid.Parse("01938a00-0000-7000-8000-000000000011");
    private static readonly Guid CarteiraPj = Guid.Parse("01938a00-0000-7000-8000-000000000012");
    private static readonly Guid Transferencia = Guid.Parse("01938a00-0000-7000-8000-000000000021");
    private static readonly Guid Cobranca = Guid.Parse("01938a00-0000-7000-8000-000000000031");
    private static readonly Guid EventoPublicado = Guid.Parse("01938a00-0000-7000-8000-000000000041");
    private static readonly Guid EventoPendente = Guid.Parse("01938a00-0000-7000-8000-000000000042");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BancoVazio_CriaOsSeteSchemas()
    {
        var cs = await PostgresCompartilhado.CriarConnectionStringAsync();

        await MigrarAsync(cs, Ct);

        foreach (var schema in Schemas.Where(s => s != "public"))
        {
            var historico = await HistoricoAsync(cs, schema, Ct);
            Assert.EndsWith("_Inicial", historico[0].Split(' ')[0], StringComparison.Ordinal);
            Assert.Equal(MigracoesEsperadas(schema), historico.Count);
        }

        Assert.Empty(await ObjetosNoPublicAsync(cs, Ct));
    }

    /// <summary>Tabela e índices das notificações ao cliente (specs/028-notificacoes-clientes, data-model §1; T008).</summary>
    [Fact]
    public async Task BancoVazio_CriaNotificacoesClienteComIndices()
    {
        var cs = await PostgresCompartilhado.CriarConnectionStringAsync();

        await MigrarAsync(cs, Ct);

        Assert.Equal(
            ["criado_em", "evento_id", "id", "lida_em", "mensagem", "recurso_id", "recurso_tipo", "tipo", "titulo", "usuario_id"],
            await ListarAsync(cs, "SELECT column_name FROM information_schema.columns WHERE table_schema = 'notificacoes' AND table_name = 'notificacoes_cliente' ORDER BY 1", Ct));
        Assert.Equal(
            [
                "CREATE INDEX ix_notificacoes_cliente_criado ON notificacoes.notificacoes_cliente USING btree (criado_em)",
                "CREATE INDEX ix_notificacoes_cliente_nao_lidas ON notificacoes.notificacoes_cliente USING btree (usuario_id) WHERE (lida_em IS NULL)",
                "CREATE INDEX ix_notificacoes_cliente_usuario_criado ON notificacoes.notificacoes_cliente USING btree (usuario_id, criado_em DESC, id DESC)",
                "CREATE UNIQUE INDEX pk_notificacoes_cliente ON notificacoes.notificacoes_cliente USING btree (id)",
                "CREATE UNIQUE INDEX ux_notificacoes_cliente_evento ON notificacoes.notificacoes_cliente USING btree (evento_id, usuario_id, tipo)",
            ],
            await ListarAsync(cs, "SELECT indexdef FROM pg_indexes WHERE schemaname = 'notificacoes' AND tablename = 'notificacoes_cliente' ORDER BY indexname", Ct));
    }

    /// <summary>Marcador e índice do lembrete de vencimento (specs/028-notificacoes-clientes, data-model §3; T035).</summary>
    [Fact]
    public async Task BancoVazio_CriaMarcadorDeLembreteNasFaturas()
    {
        var cs = await PostgresCompartilhado.CriarConnectionStringAsync();

        await MigrarAsync(cs, Ct);

        Assert.Equal(
            ["timestamp with time zone|YES"],
            await ListarAsync(cs, "SELECT data_type || '|' || is_nullable FROM information_schema.columns WHERE table_schema = 'cartoes' AND table_name = 'faturas' AND column_name = 'lembrete_vencimento_em'", Ct));
        Assert.Equal(
            ["CREATE INDEX ix_faturas_lembrete_pendente ON cartoes.faturas USING btree (vencimento) WHERE ((liberada_em IS NOT NULL) AND (paga_em IS NULL) AND (lembrete_vencimento_em IS NULL))"],
            await ListarAsync(cs, "SELECT indexdef FROM pg_indexes WHERE schemaname = 'cartoes' AND indexname = 'ix_faturas_lembrete_pendente'", Ct));
        Assert.Single(await ListarAsync(cs, "SELECT indexname FROM pg_indexes WHERE schemaname = 'cartoes' AND indexname = 'ix_faturas_inadimplencia_a_avisar'", Ct));
    }

    /// <summary>Cobrança direcionada (specs/028-notificacoes-clientes, data-model §2; T056).</summary>
    [Fact]
    public async Task BancoVazio_CriaDestinatarioNasCobrancas()
    {
        var cs = await PostgresCompartilhado.CriarConnectionStringAsync();

        await MigrarAsync(cs, Ct);

        Assert.Equal(
            ["uuid|YES"],
            await ListarAsync(cs, "SELECT data_type || '|' || is_nullable FROM information_schema.columns WHERE table_schema = 'cobrancas' AND table_name = 'cobrancas' AND column_name = 'destinatario_usuario_id'", Ct));
        Assert.Equal(
            ["CREATE INDEX ix_cobrancas_destinatario ON cobrancas.cobrancas USING btree (destinatario_usuario_id, criado_em DESC) WHERE (destinatario_usuario_id IS NOT NULL)"],
            await ListarAsync(cs, "SELECT indexdef FROM pg_indexes WHERE schemaname = 'cobrancas' AND indexname = 'ix_cobrancas_destinatario'", Ct));
    }

    /// <summary>
    /// Migration BandeiraExterna sobre um banco existente (specs/025-bandeira-externa, FR-015; T050): todo cartão vira
    /// pendente, com a cópia igual ao disponível de antes e o consumo guardado; as autorizações aprovadas antigas ficam,
    /// com origem Banco.
    /// </summary>
    private static void AssertCartoesConvertidos(SortedDictionary<string, List<string>> antes, SortedDictionary<string, List<string>> depois)
    {
        var registros = depois["cartoes.registro_inicial_bandeira"].Select(l => System.Text.Json.JsonDocument.Parse(l).RootElement)
            .ToDictionary(r => r.GetProperty("cartao_id").GetGuid(), r => r.GetProperty("limite_utilizado").GetDecimal());
        var cartoesDepois = depois["cartoes.cartoes"].Select(l => System.Text.Json.JsonDocument.Parse(l).RootElement)
            .ToDictionary(c => c.GetProperty("id").GetGuid());
        Assert.Equal(antes["cartoes.cartoes"].Count, cartoesDepois.Count);
        foreach (var linha in antes["cartoes.cartoes"])
        {
            var cartao = System.Text.Json.JsonDocument.Parse(linha).RootElement;
            var id = cartao.GetProperty("id").GetGuid();
            var (total, utilizado) = (cartao.GetProperty("limite_total").GetDecimal(), cartao.GetProperty("limite_utilizado").GetDecimal());
            var convertido = cartoesDepois[id];
            Assert.Equal(("PendenteRegistro", total - utilizado, 0L), (convertido.GetProperty("estado").GetString(), convertido.GetProperty("limite_disponivel_informado").GetDecimal(), convertido.GetProperty("versao_limite").GetInt64()));
            Assert.False(convertido.TryGetProperty("limite_utilizado", out _));
            Assert.Equal(utilizado, registros[id]);
        }

        var autorizacoes = depois["cartoes.autorizacoes_cartao"].Select(l => System.Text.Json.JsonDocument.Parse(l).RootElement).ToList();
        Assert.Equal(antes["cartoes.autorizacoes_cartao"].Count, autorizacoes.Count);
        Assert.All(autorizacoes, a => Assert.Equal("Banco", a.GetProperty("origem_decisao").GetString()));
    }

    /// <summary>
    /// Migration Parcelamento sobre um banco existente (specs/026-parcelamento-compras, R11; T022): tudo o que havia é à
    /// vista, com total igual ao valor, parcela 1 de 1 e faturas na sequência 1; as demais colunas não mudam.
    /// </summary>
    private static void AssertParcelamentoPreenchido(SortedDictionary<string, List<string>> antes, SortedDictionary<string, List<string>> depois)
    {
        static List<System.Text.Json.JsonElement> Ler(SortedDictionary<string, List<string>> fotos, string tabela) =>
            [.. fotos[tabela].Select(l => System.Text.Json.JsonDocument.Parse(l).RootElement)];

        foreach (var tabela in new[] { "cartoes.compras_cartao", "cartoes.autorizacoes_cartao" })
        {
            var linhas = Ler(depois, tabela);
            Assert.Equal(antes[tabela].Count, linhas.Count);
            Assert.NotEmpty(linhas);
            Assert.All(linhas, l => Assert.Equal((l.GetProperty("valor").GetDecimal(), (short)1), (l.GetProperty("total").GetDecimal(), l.GetProperty("parcelas").GetInt16())));
        }

        Assert.All(Ler(depois, "cartoes.compras_cartao"), c => Assert.Equal(0m, c.GetProperty("juros_percentual").GetDecimal()));
        var lancamentos = Ler(depois, "cartoes.lancamentos_fatura");
        Assert.Equal(antes["cartoes.lancamentos_fatura"].Count, lancamentos.Count);
        Assert.All(lancamentos, l => Assert.Equal(((short)1, (short)1), (l.GetProperty("numero_parcela").GetInt16(), l.GetProperty("quantidade_parcelas").GetInt16())));
        var faturas = Ler(depois, "cartoes.faturas");
        Assert.NotEmpty(faturas);
        Assert.All(faturas, f => Assert.Equal((short)1, f.GetProperty("sequencia").GetInt16()));
    }

    /// <summary>
    /// Migration PagamentoParcialEstorno sobre um banco existente (specs/027-pagamento-parcial-estorno, R11; T013): débitos
    /// = total, sem créditos nem juros; a fatura paga liberou o total e a aberta não tem valor liberado; os lançamentos são
    /// todos <c>Compra</c>, sem juros.
    /// </summary>
    private static void AssertPagamentoParcialPreenchido(SortedDictionary<string, List<string>> antes, SortedDictionary<string, List<string>> depois)
    {
        var faturas = depois["cartoes.faturas"].Select(l => System.Text.Json.JsonDocument.Parse(l).RootElement).ToList();
        Assert.Equal(antes["cartoes.faturas"].Count, faturas.Count);
        Assert.Contains(faturas, f => f.GetProperty("paga_em").ValueKind != System.Text.Json.JsonValueKind.Null);
        Assert.Contains(faturas, f => f.GetProperty("paga_em").ValueKind == System.Text.Json.JsonValueKind.Null);
        foreach (var f in faturas)
        {
            var total = f.GetProperty("total").GetDecimal();
            Assert.Equal((total, 0m, 0m), (f.GetProperty("debitos").GetDecimal(), f.GetProperty("creditos").GetDecimal(), f.GetProperty("juros_lancados").GetDecimal()));
            Assert.Equal(System.Text.Json.JsonValueKind.Null, f.GetProperty("encerrada_em").ValueKind);
            var liberado = f.GetProperty("valor_liberado");
            if (f.GetProperty("paga_em").ValueKind == System.Text.Json.JsonValueKind.Null)
            {
                Assert.Equal(System.Text.Json.JsonValueKind.Null, liberado.ValueKind);
            }
            else
            {
                Assert.Equal(total, liberado.GetDecimal());
            }
        }

        var lancamentos = depois["cartoes.lancamentos_fatura"].Select(l => System.Text.Json.JsonDocument.Parse(l).RootElement).ToList();
        Assert.NotEmpty(lancamentos);
        Assert.All(lancamentos, l => Assert.Equal(("Compra", 0m), (l.GetProperty("tipo").GetString(), l.GetProperty("valor_juros").GetDecimal())));
    }

    /// <summary>
    /// A Inicial e, em Cartões e Cobranças, as migrations da bandeira externa (specs/025-bandeira-externa); em Cartões, também
    /// as do parcelamento (specs/026-parcelamento-compras) e do pagamento parcial e estorno
    /// (specs/027-pagamento-parcial-estorno).
    /// </summary>
    private static int MigracoesEsperadas(string schema) => schema switch
    {
        "cartoes" => 5, // + LembreteVencimento (specs/028-notificacoes-clientes)
        "cobrancas" => 4, // + CobrancaDirecionada (specs/028-notificacoes-clientes)
        "contas" => 2, // + DividasCarteira (specs/027-pagamento-parcial-estorno)
        "notificacoes" => 2, // + NotificacoesCliente (specs/028-notificacoes-clientes)
        _ => 1,
    };

    [Fact]
    public async Task BancoExistente_PreservaTudoEMoveOOutbox()
    {
        var cs = await PrepararBancoNaMainPopuladoAsync();
        var tabelasDosModulos = await TabelasAsync(cs, SchemasDosModulos, Ct);
        var modulosAntes = await FotografarLinhasAsync(cs, tabelasDosModulos, Ct);
        var outboxAntes = await FotografarLinhasAsync(cs, ["public.outbox_eventos", "public.eventos_processados"], Ct);
        var sequenciaAntes = await EscalarAsync<long>(cs, "SELECT last_value FROM contas.seq_numero_conta_one_bank", Ct);
        Assert.All(modulosAntes.Where(t => !EhSemeada(t.Key) && !EhIdentidadeSemLinhas(t.Key)), t => Assert.NotEmpty(t.Value));

        await MigrarAsync(cs, Ct);

        // Cartões, autorizações e faturas ganham as colunas da bandeira externa (specs/025-bandeira-externa, T050); compras e
        // lançamentos, as do parcelamento (specs/026-parcelamento-compras, T022); recebíveis, a suspensão do estorno
        // (specs/027-pagamento-parcial-estorno); o resto fica igual, linha a linha.
        string[] alteradas = ["cartoes.cartoes", "cartoes.autorizacoes_cartao", "cartoes.faturas", "cartoes.compras_cartao", "cartoes.lancamentos_fatura", "cobrancas.recebiveis", "cobrancas.cobrancas"];
        var modulosDepois = await FotografarLinhasAsync(cs, tabelasDosModulos, Ct);
        modulosDepois["cartoes.registro_inicial_bandeira"] = (await FotografarLinhasAsync(cs, ["cartoes.registro_inicial_bandeira"], Ct))["cartoes.registro_inicial_bandeira"];
        Assert.Equal(
            modulosAntes.Where(t => !alteradas.Contains(t.Key)),
            modulosDepois.Where(t => !alteradas.Contains(t.Key) && t.Key != "cartoes.registro_inicial_bandeira"));
        AssertCartoesConvertidos(modulosAntes, modulosDepois);
        AssertParcelamentoPreenchido(modulosAntes, modulosDepois);
        AssertPagamentoParcialPreenchido(modulosAntes, modulosDepois);
        var recebiveis = modulosDepois["cobrancas.recebiveis"].Select(l => System.Text.Json.JsonDocument.Parse(l).RootElement).ToList();
        Assert.Equal(modulosAntes["cobrancas.recebiveis"].Count, recebiveis.Count);
        Assert.All(recebiveis, r => Assert.Equal(System.Text.Json.JsonValueKind.Null, r.GetProperty("suspenso_em").ValueKind));

        // As cobranças existentes continuam por link (specs/028-notificacoes-clientes, T056): só a coluna nova, nula.
        var cobrancasDepois = modulosDepois["cobrancas.cobrancas"].Select(l => System.Text.Json.JsonDocument.Parse(l).RootElement).ToList();
        Assert.Equal(modulosAntes["cobrancas.cobrancas"].Count, cobrancasDepois.Count);
        Assert.All(cobrancasDepois, c => Assert.Equal(System.Text.Json.JsonValueKind.Null, c.GetProperty("destinatario_usuario_id").ValueKind));
        Assert.Equal(
            outboxAntes.Values,
            (await FotografarLinhasAsync(cs, ["mensageria.outbox_eventos", "mensageria.eventos_processados"], Ct)).Values);
        Assert.Equal(sequenciaAntes, await EscalarAsync<long>(cs, "SELECT last_value FROM contas.seq_numero_conta_one_bank", Ct));
        Assert.Equal(
            ["ix_outbox_eventos_pendentes", "pk_eventos_processados", "pk_outbox_eventos"],
            await ListarAsync(cs, "SELECT indexname FROM pg_indexes WHERE schemaname = 'mensageria' AND tablename <> '__EFMigrationsHistory' ORDER BY 1", Ct));
        Assert.Empty(await ObjetosNoPublicAsync(cs, Ct));
        foreach (var schema in Schemas.Where(s => s != "public"))
        {
            var historico = await HistoricoAsync(cs, schema, Ct);
            Assert.EndsWith("_Inicial", historico[0].Split(' ')[0], StringComparison.Ordinal);
            Assert.Equal(MigracoesEsperadas(schema), historico.Count);
        }
    }

    /// <summary>US3, cenário 4: o pendente é publicado e o já processado, entregue de novo, é descartado.</summary>
    [Fact]
    public async Task BancoExistente_EventoPendentePublicadoEDuplicadoDescartado()
    {
        var cs = await PrepararBancoNaMainPopuladoAsync();
        await MigrarAsync(cs, Ct);

        await using var worker = new BankWorkerFactory(cs, await RabbitMqCompartilhado.CriarVirtualHostAsync());
        await worker.IniciarProntoAsync();

        Assert.True(await BankWorkerFactory.AguardarAsync(
            async () => await EscalarAsync<long>(
                cs, $"SELECT count(*) FROM mensageria.outbox_eventos WHERE id = '{EventoPendente}' AND publicado_em IS NOT NULL", Ct) == 1,
            TimeSpan.FromSeconds(30)));

        var (conexao, canal) = await worker.AbrirCanalAsync(Ct);
        await using (conexao)
        await using (canal)
        {
            await BankWorkerFactory.PublicarAsync(
                canal, ConsumoIdempotenteTests.Payload(EventoPublicado, UsuarioPf, UsuarioPj), EventoPublicado.ToString(), cancellationToken: Ct);
        }

        Assert.True(await BankWorkerFactory.AguardarAsync(() =>
            worker.Medicoes.Any(m => m.Nome == "banco.eventos.processados" && m.Tags["status"] == "duplicado")));
        Assert.Equal(1, await EscalarAsync<long>(
            cs, $"SELECT count(*) FROM mensageria.eventos_processados WHERE evento_id = '{EventoPublicado}'", Ct));
        Assert.Equal(2, await EscalarAsync<long>(
            cs, $"SELECT count(*) FROM notificacoes.notificacoes_auditoria WHERE evento_id = '{EventoPublicado}'", Ct));
    }

    [Theory]
    [InlineData("public", "%_RemoverNotificacoesDoNucleo", "mensageria", "RemoverNotificacoesDoNucleo")]
    [InlineData("notificacoes", "%_MoverParaSchemaNotificacoes", "notificacoes", "MoverParaSchemaNotificacoes")]
    public async Task BancoDesatualizado_FalhaSemMigrar(string schema, string migracao, string contexto, string esperada)
    {
        var cs = await PostgresCompartilhado.CriarConnectionStringAsync();
        await AplicarBancoNaMainAsync(cs, Ct);
        await ExecutarAsync(cs, $"DELETE FROM {schema}.\"__EFMigrationsHistory\" WHERE \"MigrationId\" LIKE '{migracao}'", Ct);
        var antes = await EstruturaAsync(cs, Ct);

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() => MigrarAsync(cs, Ct));

        Assert.Contains(contexto, excecao.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Desatualizado", excecao.Message, StringComparison.Ordinal);
        Assert.Contains(esperada, excecao.Message, StringComparison.Ordinal);
        Assert.Equal(antes, await EstruturaAsync(cs, Ct));
    }

    [Fact]
    public async Task BancoVazioEExistente_TemAMesmaEstrutura()
    {
        var vazio = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarAsync(vazio, Ct);
        var existente = await PostgresCompartilhado.CriarConnectionStringAsync();
        await AplicarBancoNaMainAsync(existente, Ct);
        await MigrarAsync(existente, Ct);

        var doVazio = await EstruturaAsync(vazio, Ct);
        var doExistente = await EstruturaAsync(existente, Ct);

        var soNoVazio = doVazio.Except(doExistente, StringComparer.Ordinal).ToList();
        var soNoExistente = doExistente.Except(doVazio, StringComparer.Ordinal).ToList();
        Assert.True(
            soNoVazio.Count == 0 && soNoExistente.Count == 0,
            "Só no banco vazio migrado:" + Environment.NewLine + string.Join(Environment.NewLine, soNoVazio) + Environment.NewLine +
            "Só no banco existente migrado:" + Environment.NewLine + string.Join(Environment.NewLine, soNoExistente));
    }

    /// <summary>US3, cenário 5 (FR-015): reiniciar não converte nem aplica nada.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SegundaInicializacao_NaoAplicaNada(bool bancoNaMain)
    {
        var cs = await PostgresCompartilhado.CriarConnectionStringAsync();
        if (bancoNaMain)
        {
            await AplicarBancoNaMainAsync(cs, Ct);
        }

        await MigrarAsync(cs, Ct);
        var antes = await EstruturaAsync(cs, Ct);

        await MigrarAsync(cs, Ct);

        Assert.Equal(antes, await EstruturaAsync(cs, Ct));
    }

    private static async Task<string> PrepararBancoNaMainPopuladoAsync()
    {
        var cs = await PostgresCompartilhado.CriarConnectionStringAsync();
        await AplicarBancoNaMainAsync(cs, Ct);
        await PopularAsync(cs);
        return cs;
    }

    private static bool EhSemeada(string tabela) => tabela is "contas.bancos" or "cartoes.bandeiras";

    private static bool EhIdentidadeSemLinhas(string tabela) => tabela is "identidade.sessoes" or "identidade.credenciais_renovacao";

    /// <summary>
    /// Dados de teste nos schemas da main, respeitando checks e chaves: usuários PF e PJ com carteiras e lançamentos de
    /// abertura, uma conta externa, uma transferência com os lançamentos, um cartão com fatura, autorização, compra e
    /// lançamento de fatura, uma cobrança paga com recebível, duas notificações, dois eventos no outbox (publicado e
    /// pendente) e o processado do publicado.
    /// </summary>
    private static Task PopularAsync(string cs) => ExecutarAsync(cs, $$"""
        INSERT INTO identidade.usuarios VALUES
          ('{{UsuarioPf}}', 'Pessoa Física', 'pf@exemplo.com', '52998224725', 'PessoaFisica', 'hash-pf', '2026-11-01T10:00:00Z'),
          ('{{UsuarioPj}}', 'Loja PJ Ltda', 'pj@exemplo.com', '11222333000181', 'PessoaJuridica', 'hash-pj', '2026-11-01T10:05:00Z');

        INSERT INTO contas.carteiras VALUES
          ('{{CarteiraPf}}', '{{UsuarioPf}}', 990.00, 'BRL', '2026-11-02T10:00:00Z', '001', '0001', '00000001',
           contas.calcular_digito_conta('0001', '00000001'), 'conta_corrente'),
          ('{{CarteiraPj}}', '{{UsuarioPj}}', 1110.00, 'BRL', '2026-11-02T10:00:00Z', '001', '0001', '00000002',
           contas.calcular_digito_conta('0001', '00000002'), 'conta_corrente');
        SELECT setval('contas.seq_numero_conta_one_bank', 2);

        INSERT INTO contas.contas_externas VALUES
          ('01938a00-0000-7000-8000-000000000013', '002', '1234', '00012345', contas.calcular_digito_conta('1234', '00012345'),
           'conta_poupanca', 'Titular Externo', '39053344705', '2026-11-03T10:00:00Z');

        INSERT INTO contas.lancamentos VALUES
          ('01938a00-0000-7000-8000-000000000051', '{{CarteiraPf}}', 'Abertura', 'Entrada', 1000.00, NULL, '2026-11-01T10:00:00Z', NULL, NULL),
          ('01938a00-0000-7000-8000-000000000052', '{{CarteiraPj}}', 'Abertura', 'Entrada', 1000.00, NULL, '2026-11-01T10:05:00Z', NULL, NULL),
          ('01938a00-0000-7000-8000-000000000053', '{{CarteiraPf}}', 'Transferencia', 'Saida', 10.00, 'Almoço', '2026-11-02T10:00:00Z', '{{Transferencia}}', 'Transferencia'),
          ('01938a00-0000-7000-8000-000000000054', '{{CarteiraPj}}', 'Transferencia', 'Entrada', 10.00, 'Almoço', '2026-11-02T10:00:00Z', '{{Transferencia}}', 'Transferencia');

        INSERT INTO transferencias.transferencias VALUES
          ('{{Transferencia}}', '01938a00-0000-7000-8000-000000000022', '{{CarteiraPf}}', '{{CarteiraPj}}', 10.00, 'Almoço', 'Concluida', '2026-11-02T10:00:00Z');

        INSERT INTO cartoes.cartoes VALUES
          ('01938a00-0000-7000-8000-000000000061', '{{UsuarioPf}}', '001', 'PESSOA FISICA', '1234', 2030, 12, 0,
           'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=', 1000.00, 100.00, '2026-11-01T11:00:00Z');
        INSERT INTO cartoes.faturas VALUES
          ('01938a00-0000-7000-8000-000000000062', '01938a00-0000-7000-8000-000000000061', '2026-11-01', '2026-10-25', '2026-11-24',
           '2026-12-04', 100.00, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
          ('01938a00-0000-7000-8000-000000000067', '01938a00-0000-7000-8000-000000000061', '2026-10-01', '2026-09-25', '2026-10-24',
           '2026-11-04', 40.00, '2026-10-25T10:00:00Z', '2026-11-04T10:00:00Z', 15.00, 0, 0.00, 40.00, '01938a00-0000-7000-8000-000000000068');
        INSERT INTO cartoes.autorizacoes_cartao VALUES
          ('01938a00-0000-7000-8000-000000000063', '{{Cobranca}}', '{{UsuarioPf}}', '01938a00-0000-7000-8000-000000000061', '001',
           '1234', 100.00, 'Aprovada', NULL, 'A1B2C3', '01938a00-0000-7000-8000-000000000064', '2026-11-05T10:00:00Z');
        INSERT INTO cartoes.compras_cartao VALUES
          ('01938a00-0000-7000-8000-000000000065', '01938a00-0000-7000-8000-000000000061', '{{Cobranca}}',
           '01938a00-0000-7000-8000-000000000063', '01938a00-0000-7000-8000-000000000062', 'Loja PJ Ltda', 'Cobrança paga',
           100.00, '2026-11-05', '2026-11-05T10:00:00Z');
        INSERT INTO cartoes.lancamentos_fatura VALUES
          ('01938a00-0000-7000-8000-000000000066', '01938a00-0000-7000-8000-000000000062', '01938a00-0000-7000-8000-000000000065',
           'Loja PJ Ltda', 'Cobrança paga', 100.00, '2026-11-05', '2026-11-05T10:00:00Z');

        INSERT INTO cobrancas.cobrancas VALUES
          ('{{Cobranca}}', '{{UsuarioPj}}', '{{CarteiraPj}}', 100.00, 'Cobrança paga', 'Paga', '{{UsuarioPf}}', '001', '1234',
           'A1B2C3', '2026-11-05T10:00:00Z', NULL, NULL, '2026-11-04T10:00:00Z', NULL, 'ABCD2345');
        INSERT INTO cobrancas.recebiveis VALUES
          ('01938a00-0000-7000-8000-000000000032', '{{Cobranca}}', '{{UsuarioPj}}', '{{CarteiraPj}}', 100.00, 0.00, 100.00,
           '2026-12-05', 'Pendente', '2026-11-05T10:00:00Z', NULL, NULL);

        INSERT INTO notificacoes.notificacoes_auditoria VALUES
          ('01938a00-0000-7000-8000-000000000071', '{{EventoPublicado}}', '{{UsuarioPf}}', 'comprovante_envio', 'simulado',
           'Você enviou R$ 10,00 para Loja PJ Ltda.', '2026-11-02T10:00:01Z'),
          ('01938a00-0000-7000-8000-000000000072', '{{EventoPublicado}}', '{{UsuarioPj}}', 'aviso_credito', 'simulado',
           'Você recebeu R$ 10,00 de Pessoa Física.', '2026-11-02T10:00:01Z');

        INSERT INTO public.outbox_eventos VALUES
          ('{{EventoPublicado}}', 'transferencia.concluida', 1, '{{ConsumoIdempotenteTests.Payload(EventoPublicado, UsuarioPf, UsuarioPj)}}',
           '2026-11-02T10:00:00Z', '2026-11-02T10:00:01Z', NULL, NULL),
          ('{{EventoPendente}}', 'transferencia.concluida', 1, '{{ConsumoIdempotenteTests.Payload(EventoPendente, UsuarioPf, UsuarioPj)}}',
           '2026-11-06T10:00:00Z', NULL, NULL, NULL);
        INSERT INTO public.eventos_processados VALUES
          ('{{EventoPublicado}}', 'notificacoes-transferencias', '2026-11-02T10:00:01Z');
        """, Ct);
}
