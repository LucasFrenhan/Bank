using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Restrições do schema (specs/014-cartao-credito-cobrancas, data-model; FR-003, FR-017, FR-020, FR-023, FR-026). SQL só de
/// teste.
/// </summary>
public class RestricoesCartoesTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string SemPagamento = "pagador_usuario_id = NULL, codigo_bandeira = NULL, ultimos_digitos_cartao = NULL, codigo_autorizacao = NULL, paga_em = NULL";

    public static TheoryData<string, string> Invalidos() => new()
    {
        { "UPDATE cartoes.cartoes SET limite_total = 0", "ck_cartoes_limite" },
        { "UPDATE cartoes.cartoes SET estado = 'Outro'", "ck_cartoes_estado" },
        { "UPDATE cartoes.cartoes SET versao_limite = -1", "ck_cartoes_versao_limite" },
        { "UPDATE cartoes.cartoes SET estado = 'Ativo'", "ck_cartoes_registro_coerente" },
        { "UPDATE cartoes.cartoes SET registrado_em = now()", "ck_cartoes_registro_coerente" },
        { "UPDATE cartoes.registro_inicial_bandeira SET limite_utilizado = -0.01", "ck_registro_inicial_bandeira_limite" },
        { "UPDATE cartoes.cartoes SET ultimos_digitos = '12a4'", "ck_cartoes_ultimos_digitos" },
        { "UPDATE cartoes.cartoes SET validade_mes = 13", "ck_cartoes_validade" },
        { "UPDATE cartoes.cartoes SET variacao = 5", "ck_cartoes_variacao" },
        { "UPDATE cartoes.cartoes SET codigo_bandeira = '003'", "fk_cartoes_bandeiras" },
        { "UPDATE cobrancas.cobrancas SET valor = 0", "ck_cobrancas_valor_positivo" },
        { "UPDATE cobrancas.cobrancas SET codigo = '7K3F9QX0'", "ck_cobrancas_codigo" },
        { "UPDATE cobrancas.cobrancas SET codigo = '7k3f9qxm'", "ck_cobrancas_codigo" },
        { "UPDATE cobrancas.cobrancas SET codigo = '7K3F9QX'", "ck_cobrancas_codigo" },
        { "UPDATE cobrancas.cobrancas SET status = 'Outro', pagador_usuario_id = NULL, codigo_bandeira = NULL, ultimos_digitos_cartao = NULL, codigo_autorizacao = NULL, paga_em = NULL", "ck_cobrancas_status" },
        { "UPDATE cobrancas.cobrancas SET status = 'Pendente'", "ck_cobrancas_paga_coerente" },
        { "UPDATE cobrancas.cobrancas SET codigo_autorizacao = NULL", "ck_cobrancas_paga_coerente" },
        { "UPDATE cobrancas.cobrancas SET cancelada_em = now()", "ck_cobrancas_cancelada_coerente" },
        // Recusa pela destinatária, expiração e prazo (specs/030-cobrancas-recebidas, data-model §1; T008).
        { $"UPDATE cobrancas.cobrancas SET status = 'Recusada', {SemPagamento}", "ck_cobrancas_recusada_coerente" },
        { "UPDATE cobrancas.cobrancas SET recusada_em = now()", "ck_cobrancas_recusada_coerente" },
        { $"UPDATE cobrancas.cobrancas SET status = 'Expirada', {SemPagamento}", "ck_cobrancas_expirada_coerente" },
        { "UPDATE cobrancas.cobrancas SET expirada_em = now()", "ck_cobrancas_expirada_coerente" },
        { "UPDATE cobrancas.cobrancas SET valida_ate = current_date", "ck_cobrancas_validade" }, // por link
        { $"UPDATE cobrancas.cobrancas SET status = 'Pendente', destinatario_usuario_id = gen_random_uuid(), {SemPagamento}", "ck_cobrancas_validade" },
        { "UPDATE cobrancas.cobrancas SET ultima_recusa_motivo = 'FaturaVencida'", "ck_cobrancas_recusa_coerente" },
        { "UPDATE cobrancas.cobrancas SET ultima_recusa_motivo = 'Outro', ultima_recusa_em = now()", "ck_cobrancas_recusa_motivo" },
        { "UPDATE cartoes.faturas SET vencimento = fechamento", "ck_faturas_datas" },
        { "UPDATE cartoes.faturas SET total = total + 1", "ck_faturas_debitos_creditos" }, // specs/027-pagamento-parcial-estorno
        { "UPDATE cartoes.faturas SET juros_lancados = debitos + 1", "ck_faturas_debitos_creditos" },
        { "UPDATE cartoes.faturas SET creditos = -1, total = GREATEST(0, debitos + 1)", "ck_faturas_debitos_creditos" },
        { "UPDATE cartoes.faturas SET encerrada_em = now()", "ck_faturas_encerrada" },
        { "UPDATE cartoes.faturas SET paga_em = now(), liberada_em = now(), taxa_juros_mensal = 15, dias_atraso = 0, juros = 0, valor_pago = total, chave_idempotencia = gen_random_uuid(), valor_liberado = total + 1", "ck_faturas_pagamento_coerente" },
        { "UPDATE cartoes.faturas SET paga_em = now(), taxa_juros_mensal = 15, dias_atraso = 0, juros = 0, valor_pago = total - 0.01, chave_idempotencia = gen_random_uuid(), valor_liberado = 0", "ck_faturas_pagamento_coerente" },
        { "UPDATE cartoes.faturas SET paga_em = now()", "ck_faturas_pagamento_coerente" },
        { "UPDATE cartoes.faturas SET paga_em = now(), liberada_em = now(), taxa_juros_mensal = 15, dias_atraso = 0, juros = 0, valor_pago = total + 1, chave_idempotencia = gen_random_uuid(), valor_liberado = 0", "ck_faturas_pagamento_coerente" },
        { "UPDATE cobrancas.recebiveis SET valor_liquido = valor_bruto - 1", "ck_recebiveis_valores" },
        { "UPDATE cobrancas.recebiveis SET situacao = 'Liquidado'", "ck_recebiveis_situacao_coerente" },
        { "UPDATE cobrancas.recebiveis SET situacao = 'Antecipado', recebido_em = now()", "ck_recebiveis_situacao_coerente" },
        { "UPDATE cobrancas.recebiveis SET taxa = 1, valor_liquido = valor_bruto - 1", "ck_recebiveis_situacao_coerente" },
    };

    /// <summary>Os motivos da bandeira externa cabem na cobrança (specs/025-bandeira-externa, R9; T028).</summary>
    [Theory]
    [InlineData("CartaoPendenteRegistro")]
    [InlineData("ServicoPagamentoIndisponivel")]
    [InlineData("CartaoBloqueado")]
    [InlineData("RecusadaPelaBandeira")]
    public async Task MotivoNovo_GravadoNaCobranca(string motivo)
    {
        await PrepararAsync();
        await using var contexto = factory.CriarContexto();
        // Desfeito no fim: o banco é da classe, e a recusa gravada mudaria os outros casos (ck_cobrancas_recusa_coerente).
        await using var transacao = await contexto.Database.BeginTransactionAsync(Ct);

        var linhas = await contexto.Database.ExecuteSqlRawAsync(
            "UPDATE cobrancas.cobrancas SET ultima_recusa_motivo = {0}, ultima_recusa_em = now()", [motivo], Ct);

        Assert.True(linhas > 0);
        await transacao.RollbackAsync(Ct);
    }

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task DadoInvalido_Recusado(string comando, string restricao)
    {
        await PrepararAsync();
        await using var contexto = factory.CriarContexto();

        var erro = await Assert.ThrowsAsync<PostgresException>(() => contexto.Database.ExecuteSqlRawAsync(comando, Ct));

        Assert.Equal(restricao, erro.ConstraintName);
    }

    public static TheoryData<string> Imutaveis() => new()
    {
        "UPDATE cartoes.autorizacoes_cartao SET valor = valor + 1",
        "DELETE FROM cartoes.autorizacoes_cartao",
        "UPDATE cartoes.compras_cartao SET valor = valor + 1",
        "DELETE FROM cartoes.compras_cartao",
        "UPDATE cartoes.lancamentos_fatura SET valor = valor + 1",
        "DELETE FROM cartoes.lancamentos_fatura",
    };

    [Theory]
    [MemberData(nameof(Imutaveis))]
    public async Task RegistroFinanceiro_EhImutavel(string comando)
    {
        await PrepararAsync();
        await using var contexto = factory.CriarContexto();

        var erro = await Assert.ThrowsAsync<PostgresException>(() => contexto.Database.ExecuteSqlRawAsync(comando, Ct));

        Assert.Equal(PostgresErrorCodes.RestrictViolation, erro.SqlState);
    }

    public static TheoryData<string, string> Duplicados() => new()
    {
        { "INSERT INTO cartoes.cartoes (id, usuario_id, codigo_bandeira, nome_impresso, ultimos_digitos, validade_ano, validade_mes, variacao, impressao_digital, limite_total, criado_em, estado, limite_disponivel_informado, versao_limite) SELECT gen_random_uuid(), usuario_id, codigo_bandeira, nome_impresso, ultimos_digitos, validade_ano, validade_mes, variacao, 'outra', limite_total, criado_em, 'PendenteRegistro', limite_total, 0 FROM cartoes.cartoes LIMIT 1", "ux_cartoes_usuario_id" },
        { "INSERT INTO cartoes.lancamentos_fatura SELECT gen_random_uuid(), fatura_id, compra_id, estabelecimento, descricao, valor, data_compra, lancado_em FROM cartoes.lancamentos_fatura LIMIT 1", "ux_lancamentos_fatura_compra_parcela" },
        // Tipos de lançamento (specs/027-pagamento-parcial-estorno, data-model §1): só por INSERT, porque a tabela é imutável.
        { "INSERT INTO cartoes.lancamentos_fatura (id, fatura_id, compra_id, estabelecimento, descricao, valor, data_compra, lancado_em, tipo, estorno_id) SELECT gen_random_uuid(), fatura_id, compra_id, estabelecimento, descricao, valor, data_compra, lancado_em, 'Estorno', gen_random_uuid() FROM cartoes.lancamentos_fatura LIMIT 1", "ck_lancamentos_fatura_valor_por_tipo" },
        { "INSERT INTO cartoes.lancamentos_fatura (id, fatura_id, compra_id, estabelecimento, descricao, valor, data_compra, lancado_em, tipo) SELECT gen_random_uuid(), fatura_id, compra_id, estabelecimento, descricao, valor, data_compra, lancado_em, 'SaldoAnterior' FROM cartoes.lancamentos_fatura LIMIT 1", "ck_lancamentos_fatura_vinculos" },
        { "INSERT INTO cartoes.lancamentos_fatura (id, fatura_id, compra_id, estabelecimento, descricao, valor, data_compra, lancado_em, numero_parcela, quantidade_parcelas, valor_juros) SELECT gen_random_uuid(), fatura_id, compra_id, estabelecimento, descricao, valor, data_compra, lancado_em, 2, 2, valor + 1 FROM cartoes.lancamentos_fatura LIMIT 1", "ck_lancamentos_fatura_valor_juros" },
        { "INSERT INTO cartoes.faturas (id, cartao_id, competencia, inicio, fechamento, vencimento, total, debitos) SELECT gen_random_uuid(), cartao_id, competencia, inicio, fechamento, vencimento, 0, 0 FROM cartoes.faturas LIMIT 1", "ux_faturas_cartao_competencia_sequencia" },
        // Spec 026 (R4, FR-019): uma segunda fatura não paga na competência, mesmo com outra sequência.
        { "INSERT INTO cartoes.faturas (id, cartao_id, competencia, sequencia, inicio, fechamento, vencimento, total, debitos) SELECT gen_random_uuid(), cartao_id, competencia, 2, inicio, fechamento, vencimento, 0, 0 FROM cartoes.faturas LIMIT 1", "ux_faturas_nao_paga_por_competencia" },
        { "INSERT INTO cobrancas.cobrancas (id, lojista_usuario_id, carteira_destino_id, valor, descricao, status, criado_em, codigo) SELECT gen_random_uuid(), lojista_usuario_id, carteira_destino_id, 1, 'x', 'Pendente', now(), codigo FROM cobrancas.cobrancas LIMIT 1", "ux_cobrancas_codigo" },
        { "INSERT INTO cobrancas.recebiveis SELECT gen_random_uuid(), cobranca_id, lojista_usuario_id, carteira_id, valor_bruto, taxa, valor_liquido, data_prevista, situacao, criado_em, recebido_em, chave_idempotencia FROM cobrancas.recebiveis LIMIT 1", "ux_recebiveis_cobranca_id" },
        { "INSERT INTO cartoes.autorizacoes_cartao (id, cobranca_id, pagador_usuario_id, cartao_id, codigo_bandeira, ultimos_digitos, valor, total, resultado, motivo, codigo_autorizacao, chave_idempotencia, criado_em, autorizacao_bandeira_id, origem_decisao) SELECT gen_random_uuid(), cobranca_id, pagador_usuario_id, cartao_id, codigo_bandeira, ultimos_digitos, valor, total, resultado, motivo, codigo_autorizacao, gen_random_uuid(), criado_em, autorizacao_bandeira_id, origem_decisao FROM cartoes.autorizacoes_cartao LIMIT 1", "ux_autorizacoes_cartao_cobranca_aprovada" },
        { "INSERT INTO contas.lancamentos (id, carteira_id, tipo, direcao, valor, tipo_origem, origem_id, criado_em) SELECT gen_random_uuid(), carteira_id, 'LiquidacaoRecebivel', 'Entrada', 1, 'Recebivel', id, now() FROM cobrancas.recebiveis CROSS JOIN generate_series(1, 2)", "ux_lancamentos_origem" },
        { "INSERT INTO contas.lancamentos (id, carteira_id, tipo, direcao, valor, criado_em) SELECT gen_random_uuid(), carteira_id, 'LiquidacaoRecebivel', 'Entrada', 1, now() FROM cobrancas.recebiveis LIMIT 1", "ck_lancamentos_origem" },
        { "INSERT INTO contas.lancamentos (id, carteira_id, tipo, direcao, valor, tipo_origem, origem_id, criado_em) SELECT gen_random_uuid(), carteira_id, 'PagamentoFatura', 'Saida', 1, 'Recebivel', id, now() FROM cobrancas.recebiveis LIMIT 1", "ck_lancamentos_origem" },
    };

    [Theory]
    [MemberData(nameof(Duplicados))]
    public async Task DuplicidadeOuOrigemIncoerente_Recusada(string comando, string restricao)
    {
        await PrepararAsync();
        await using var contexto = factory.CriarContexto();

        var erro = await Assert.ThrowsAsync<PostgresException>(() => contexto.Database.ExecuteSqlRawAsync(comando, Ct));

        Assert.Equal(restricao, erro.ConstraintName);
    }

    /// <summary>Com a fatura paga (adiantada), a competência aceita a sequência seguinte (specs/026-parcelamento-compras, R4).</summary>
    [Fact]
    public async Task FaturaPaga_PermiteOutraNaoPagaNaCompetencia()
    {
        await PrepararAsync();
        await using var contexto = factory.CriarContexto();
        await using var transacao = await contexto.Database.BeginTransactionAsync(Ct); // desfeita no fim: o estado é compartilhado

        await contexto.Database.ExecuteSqlRawAsync(
            """
            UPDATE cartoes.faturas SET paga_em = now(), taxa_juros_mensal = 15, dias_atraso = 0, juros = 0, valor_pago = total, chave_idempotencia = gen_random_uuid(), valor_liberado = total
            WHERE id = (SELECT id FROM cartoes.faturas LIMIT 1);
            INSERT INTO cartoes.faturas (id, cartao_id, competencia, sequencia, inicio, fechamento, vencimento, total, debitos)
            SELECT gen_random_uuid(), cartao_id, competencia, 2, inicio, fechamento, vencimento, 0, 0 FROM cartoes.faturas WHERE paga_em IS NOT NULL LIMIT 1;
            """, Ct);

        var erro = await Assert.ThrowsAsync<PostgresException>(() => contexto.Database.ExecuteSqlRawAsync(
            "INSERT INTO cartoes.faturas (id, cartao_id, competencia, sequencia, inicio, fechamento, vencimento, total, debitos) SELECT gen_random_uuid(), cartao_id, competencia, 3, inicio, fechamento, vencimento, 0, 0 FROM cartoes.faturas LIMIT 1", Ct));
        Assert.Equal("ux_faturas_nao_paga_por_competencia", erro.ConstraintName);
    }

    [Fact]
    public async Task Cobranca_SemCodigo_Recusada()
    {
        await PrepararAsync();
        await using var contexto = factory.CriarContexto();

        var erro = await Assert.ThrowsAsync<PostgresException>(() => contexto.Database.ExecuteSqlRawAsync("UPDATE cobrancas.cobrancas SET codigo = NULL", Ct));

        Assert.Equal((PostgresErrorCodes.NotNullViolation, "codigo"), (erro.SqlState, erro.ColumnName));
    }

    /// <summary>Um pagamento completo, com a compra lançada.</summary>
    private async Task PrepararAsync()
    {
        using var client = factory.CreateClient();
        await using var contexto = factory.CriarContextoCobrancas();
        await using var cartoes = factory.CriarContextoCartoes();
        if (await cartoes.LancamentosFatura.AnyAsync(Ct))
        {
            return;
        }

        var pf = await CriarPfAsync(client);
        var pj = await CriarPjAsync(client);
        var agora = DateTimeOffset.UtcNow;
        var hoje = DateOnly.FromDateTime(agora.UtcDateTime);

        var cartao = Cartao.Emitir(CartaoId.Novo(agora), Bank.Modulos.Identidade.Contratos.UsuarioId.De(pf.UsuarioId), Bandeira.Visa, "Lucas Silva", ValidadeCartao.DaEmissao(hoje), 0, "7899", "impressao", 5000m, agora);
        cartoes.RegistrosIniciaisBandeira.Add(new RegistroInicialBandeira(cartao.Id, 0m));
        var cobranca = Cobranca.Emitir(Bank.Modulos.Identidade.Contratos.UsuarioId.De(pj.UsuarioId), Bank.Modulos.Contas.Contratos.CarteiraId.De(pj.CarteiraId), ValorMonetario.Criar(100m).Valor, "Café", CodigoCobranca.Novo(), agora, hoje, "Loja");
        var fatura = Fatura.Abrir(cartao.Id, CompetenciaFatura.De(hoje), 1, agora);
        // Parte de Cartões e parte de Cobranças do pagamento aprovado (specs/021-modulo-cartoes, research R7).
        var referencia = ReferenciaCobranca.De(cobranca.Id.Valor);
        var autorizacao = AutorizacaoCartao.Aprovar(referencia, PlanoParcelamento.AVista(cobranca.Valor), cartao, Guid.NewGuid(), AutorizacaoBandeiraId.De(Guid.NewGuid()), "A1B2C3", agora);
        var compra = CompraCartao.De(autorizacao, referencia, cobranca.Descricao, PlanoParcelamento.AVista(cobranca.Valor), fatura, "Loja", hoje, agora);
        var decisao = new DecisaoBandeira(ResultadoDecisao.Aprovada, null, autorizacao.CodigoBandeira, autorizacao.UltimosDigitos, autorizacao.CodigoAutorizacao, cartao.Id.Valor, hoje, agora, 1, cobranca.Valor);
        var execucao = PagamentoCobranca.Executar(cobranca, cartao.UsuarioId, decisao, "Loja").Valor;
        contexto.AddRange(cobranca, execucao.Recebivel);
        await contexto.SaveChangesAsync(Ct);
        cartoes.AddRange(cartao, fatura, autorizacao, compra, fatura.Lancar(compra, 1, compra.Valor, agora));
        await cartoes.SaveChangesAsync(Ct);
        Assert.Equal(SituacaoRecebivel.Pendente, execucao.Recebivel.Situacao);
    }
}
