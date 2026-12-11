using Bank.Modulos.Cartoes.Application.Faturas;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.Modulos.Transferencias.Domain;
using Bank.SharedKernel.Aplicacao;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>Consulta e pagamento de faturas (specs/014-cartao-credito-cobrancas, US4 e US5; FR-027 a FR-028a).</summary>
public sealed class PagarFaturaTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private (UsuarioComCarteira Pf, Cartao Cartao) ComFaturaDisponivel(decimal valor = 1000m, decimal saldo = 5000m)
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao(saldo: saldo);
        var compra = _banco.Comprar(cartao, _banco.CriarPj(), valor).Compra;
        _banco.LancamentosFatura.Add(_banco.Faturas[^1].LancarAVista(compra, _banco.Relogio.Agora));
        _banco.Faturas[^1].Liberar(new DateOnly(2026, 12, 8), _banco.Relogio.Agora);
        Dia(9);
        return (pf, cartao);
    }

    private void Dia(int dia) => _banco.Relogio.Agora = new DateTimeOffset(2026, 12, dia, 12, 0, 0, TimeSpan.Zero);

    private Task<Bank.SharedKernel.Resultado<DetalheFatura>> PagarAsync(
        UsuarioComCarteira pf, string competencia = "2026-12", Guid? chave = null, string? sequencia = null, decimal? valor = null) =>
        _banco.PagarFatura().ExecutarAsync(new PagarFaturaComando(pf.Id, competencia, (chave ?? Guid.NewGuid()).ToString(), sequencia, valor), Ct);

    /// <summary>Compra à vista lançada na fatura não paga do ciclo de hoje (24/11/2026: competência 2026-12, aberta).</summary>
    private Fatura ComprarELancar(Cartao cartao, decimal valor)
    {
        var compra = _banco.Comprar(cartao, _banco.CriarPj(), valor).Compra;
        var fatura = _banco.Faturas.Single(f => f.Id == compra.FaturaId);
        _banco.LancamentosFatura.Add(fatura.LancarAVista(compra, _banco.Relogio.Agora));
        _banco.Saida.Eventos.Clear();
        return fatura;
    }

    /// <summary>Valor liberado no evento cartoes.fatura-paga gravado no pagamento (specs/025-bandeira-externa, R7).</summary>
    private decimal LiberadoNaBandeira()
    {
        var evento = Assert.Single(_banco.Saida.Eventos);
        Assert.Equal("cartoes.fatura-paga", evento.Tipo);
        return System.Text.Json.JsonDocument.Parse(evento.Payload).RootElement.GetProperty("valorLiberado").GetDecimal();
    }

    [Fact]
    public async Task EmDia_DebitaLancaELiberaOLimite()
    {
        var (pf, cartao) = ComFaturaDisponivel();

        var fatura = (await PagarAsync(pf)).Valor;

        Assert.Equal((SituacaoFatura.Paga, 1000m, 0, 0m, 1000m), (fatura.Situacao, fatura.Total, fatura.DiasAtraso, fatura.Juros, fatura.ValorPago));
        Assert.Equal(4000m, pf.Carteira.Saldo);
        Assert.Equal(1000m, LiberadoNaBandeira());
        Assert.Equal(5000m, cartao.LimiteDisponivelInformado); // a cópia só muda com a resposta do aviso (spec 025, R8)
        Assert.Equal((TipoLancamento.PagamentoFatura, 1000m), (_banco.Lancamentos.Single().Tipo, _banco.Lancamentos.Single().Valor));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.faturas.pagamentos" && m.Tags["vencida"] == "False" && m.Tags["tipo"] == "total");
    }

    /// <summary>Pagamento parcial (specs/027-pagamento-parcial-estorno, US1 cenário 2; FR-001 a FR-007; T019, T031).</summary>
    [Fact]
    public async Task Parcial_DebitaOValor_LancaSaldoAnteriorEJurosNaSeguinte_ELiberaOPrincipal()
    {
        var (pf, _) = ComFaturaDisponivel();

        var detalhe = (await PagarAsync(pf, valor: 300m)).Valor;

        Assert.Equal((SituacaoFatura.Paga, true, (decimal?)300m), (detalhe.Situacao, detalhe.PagamentoParcial, detalhe.ValorPago));
        Assert.Equal(4700m, pf.Carteira.Saldo);
        Assert.Equal(300m, LiberadoNaBandeira());
        var seguinte = _banco.Faturas.Single(f => f.Competencia == new DateOnly(2027, 1, 1));
        var lancamentos = _banco.LancamentosFatura.Where(l => l.FaturaId == seguinte.Id).OrderBy(l => l.Tipo).ToList();
        Assert.Equal(
            [(TipoLancamentoFatura.SaldoAnterior, 700m, 0m, (decimal?)null), (TipoLancamentoFatura.JurosSaldoAnterior, 105m, 105m, (decimal?)15m)],
            lancamentos.Select(l => (l.Tipo, l.Valor, l.ValorJuros, l.TaxaPercentual)));
        Assert.Equal((805m, 105m), (seguinte.Total, seguinte.JurosLancados));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.faturas.pagamentos" && m.Tags["tipo"] == "parcial");
    }

    [Fact]
    public async Task Parcial_SemValor_PagaOTotal()
    {
        var (pf, _) = ComFaturaDisponivel();

        var detalhe = (await PagarAsync(pf)).Valor;

        Assert.Equal((false, (decimal?)1000m), (detalhe.PagamentoParcial, detalhe.ValorPago));
        Assert.DoesNotContain(_banco.Faturas, f => f.Competencia == new DateOnly(2027, 1, 1));
    }

    [Theory]
    [InlineData("299.99")]
    [InlineData("1000.01")]
    [InlineData("300.001")]
    [InlineData("0")]
    public async Task Parcial_ValorInvalido_ErroNoCampoValor_SemDebito(string valor)
    {
        var (pf, _) = ComFaturaDisponivel();

        var resultado = await PagarAsync(pf, valor: decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal("valor", Assert.Single(resultado.Erros).Campo);
        Assert.Equal(5000m, pf.Carteira.Saldo);
        Assert.Empty(_banco.Saida.Eventos);
        Assert.Null(_banco.Faturas.Single(f => f.Competencia == new DateOnly(2026, 12, 1)).PagaEm);
    }

    [Fact]
    public async Task Parcial_MesmaChave_OutroValorDiverge()
    {
        var (pf, _) = ComFaturaDisponivel();
        var chave = Guid.NewGuid();
        Assert.True((await PagarAsync(pf, chave: chave, valor: 300m)).Sucesso);

        Assert.True((await PagarAsync(pf, chave: chave, valor: 300m)).Sucesso);
        Assert.Equal(ErrosIdempotencia.Divergente, Assert.Single((await PagarAsync(pf, chave: chave, valor: 400m)).Erros));
        Assert.Equal(ErrosIdempotencia.Divergente, Assert.Single((await PagarAsync(pf, chave: chave)).Erros));
        Assert.Equal(4700m, pf.Carteira.Saldo);
        Assert.Equal(2, _banco.LancamentosFatura.Count(l => l.FaturaOrigemId is not null));
    }

    /// <summary>US1 cenários 7 e 8: na fatura com saldo anterior, os juros são quitados primeiro.</summary>
    [Fact]
    public async Task Parcial_ComJurosLancados_QuitaOsJurosPrimeiro()
    {
        var (pf, _) = ComFaturaDisponivel();
        Assert.True((await PagarAsync(pf, valor: 300m)).Sucesso);
        LiberarJaneiro();

        var detalhe = (await PagarAsync(pf, "2027-01", valor: 300m)).Valor;

        Assert.Equal(195m, LiberadoNaBandeira()); // 300 − 105 de juros
        Assert.True(detalhe.PagamentoParcial);
        var fevereiro = _banco.Faturas.Single(f => f.Competencia == new DateOnly(2027, 2, 1));
        var saldo = _banco.LancamentosFatura.Single(l => l.FaturaId == fevereiro.Id && l.Tipo == TipoLancamentoFatura.SaldoAnterior);
        Assert.Equal((505m, 0m, 75.75m), (saldo.Valor, saldo.ValorJuros, fevereiro.JurosLancados));
    }

    /// <summary>FR-007: com mínimo baixo, o pagamento só cobre juros, libera zero e o evento vai assim mesmo.</summary>
    [Fact]
    public async Task Parcial_SoJuros_EventoComZero_JurosNoRestante()
    {
        var (pf, _) = ComFaturaDisponivel();
        Assert.True((await PagarAsync(pf, valor: 300m)).Sucesso);
        LiberarJaneiro();
        _banco.Opcoes.PagamentoMinimoPercentual = 10m;

        Assert.True((await PagarAsync(pf, "2027-01", valor: 100m)).Sucesso);

        Assert.Equal(0m, LiberadoNaBandeira());
        var fevereiro = _banco.Faturas.Single(f => f.Competencia == new DateOnly(2027, 2, 1));
        var saldo = _banco.LancamentosFatura.Single(l => l.FaturaId == fevereiro.Id && l.Tipo == TipoLancamentoFatura.SaldoAnterior);
        Assert.Equal((705m, 5m, 110.75m), (saldo.Valor, saldo.ValorJuros, fevereiro.JurosLancados)); // 5 + 705 × 15%
    }

    private void LiberarJaneiro()
    {
        var janeiro = _banco.Faturas.Single(f => f.Competencia == new DateOnly(2027, 1, 1));
        janeiro.Liberar(new DateOnly(2027, 1, 8), _banco.Relogio.Agora);
        _banco.Relogio.Agora = new DateTimeOffset(2027, 1, 9, 12, 0, 0, TimeSpan.Zero);
        _banco.Saida.Eventos.Clear();
    }

    [Fact]
    public async Task Parcial_CartaoPendente_AbateSoOPrincipal()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao(ativo: false);
        _banco.RegistrosIniciais.Add(new RegistroInicialBandeira(cartao.Id, 1500m));
        var compra = _banco.Comprar(cartao, _banco.CriarPj(), 1000m).Compra;
        _banco.LancamentosFatura.Add(_banco.Faturas[^1].LancarAVista(compra, _banco.Relogio.Agora));
        _banco.Faturas[^1].Liberar(new DateOnly(2026, 12, 8), _banco.Relogio.Agora);
        Dia(9);

        Assert.True((await PagarAsync(pf, valor: 300m)).Sucesso);

        Assert.Equal(1200m, Assert.Single(_banco.RegistrosIniciais).LimiteUtilizado);
        Assert.Empty(_banco.Saida.Eventos);
    }

    [Fact]
    public async Task Adiantamento_ValorDiferenteDoTotal_ErroNoCampoValor()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao(saldo: 5000m);
        ComprarELancar(cartao, 500m);

        var resultado = await PagarAsync(pf, valor: 200m);

        Assert.Equal("valor", Assert.Single(resultado.Erros).Campo);
        Assert.True((await PagarAsync(pf, valor: 500m)).Sucesso);
    }

    /// <summary>Adiantamento (specs/026-parcelamento-compras, US4 cenário 1; FR-016, FR-017; T057, T065).</summary>
    [Fact]
    public async Task Adiantamento_DebitaOTotalSemJuros_ELiberaNaBandeira()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao(saldo: 5000m);
        var fatura = ComprarELancar(cartao, 500m);

        var detalhe = (await PagarAsync(pf)).Valor;

        Assert.Equal((SituacaoFatura.Paga, true, 500m, 0.00m, 500m), (detalhe.Situacao, detalhe.Adiantada, detalhe.Total, detalhe.Juros, detalhe.ValorPago));
        Assert.True(fatura.Adiantada);
        Assert.Equal(4500m, pf.Carteira.Saldo);
        Assert.Equal(500m, LiberadoNaBandeira());
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.faturas.pagamentos" && m.Tags["tipo"] == "adiantamento" && m.Tags["vencida"] == "False");
    }

    /// <summary>
    /// Adiantamento com crédito de estorno (specs/027-pagamento-parcial-estorno, R3, R4; T057): a fatura fecha agora, então
    /// o crédito usado libera limite (<c>cartoes.limite-liberado</c>) e o pago, o restante (<c>cartoes.fatura-paga</c>).
    /// </summary>
    [Fact]
    public async Task Adiantamento_ComCredito_ApuraELiberaOCreditoUsado()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao(saldo: 5000m);
        var fatura = ComprarELancar(cartao, 500m);
        CenarioEstorno.Creditar(_banco, cartao, fatura, 200m);

        var detalhe = (await PagarAsync(pf, valor: 300m)).Valor;

        Assert.Equal((SituacaoFatura.Paga, true, 300m), (detalhe.Situacao, detalhe.Adiantada, detalhe.ValorPago));
        Assert.Equal(4700m, pf.Carteira.Saldo);
        Assert.Equal(["cartoes.limite-liberado", "cartoes.fatura-paga"], _banco.Saida.Eventos.Select(e => e.Tipo));
        var liberado = System.Text.Json.JsonDocument.Parse(_banco.Saida.Eventos[0].Payload).RootElement;
        Assert.Equal((fatura.Id.Valor, 200m), (liberado.GetProperty("liberacaoId").GetGuid(), liberado.GetProperty("valor").GetDecimal()));
        Assert.Equal(300m, System.Text.Json.JsonDocument.Parse(_banco.Saida.Eventos[1].Payload).RootElement.GetProperty("valorLiberado").GetDecimal());
    }

    /// <summary>US4 cenário 9; FR-016a.</summary>
    [Fact]
    public async Task Adiantamento_ComVencidaNoCartao_Recusado_SemDebitoNemEvento()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao(saldo: 5000m);
        var vencida = Fatura.Abrir(cartao.Id, CompetenciaFatura.Criar("2026-10").Valor, 1, _banco.Relogio.Agora);
        vencida.LancarAVista(CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(100m), cartao, vencida, new DateOnly(2026, 10, 1)).Compra, _banco.Relogio.Agora);
        vencida.Liberar(new DateOnly(2026, 10, 8), _banco.Relogio.Agora);
        _banco.Faturas.Add(vencida);
        var fatura = ComprarELancar(cartao, 500m);

        var resultado = await PagarAsync(pf);

        Assert.Equal(ErrosFatura.VencidaPendente, Assert.Single(resultado.Erros));
        Assert.Null(fatura.PagaEm);
        Assert.Equal(5000m, pf.Carteira.Saldo);
        Assert.Empty(_banco.Saida.Eventos);
        Assert.Equal(1, _banco.Desfeitas);
    }

    /// <summary>US4 cenário 5: a repetição devolve o resultado original sem novo débito nem nova liberação.</summary>
    [Fact]
    public async Task Adiantamento_RepetidoComAMesmaChave_SemNovoDebito()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao(saldo: 5000m);
        ComprarELancar(cartao, 500m);
        var chave = Guid.NewGuid();

        var primeira = (await PagarAsync(pf, chave: chave)).Valor;
        var segunda = (await PagarAsync(pf, chave: chave)).Valor;

        Assert.Equal((primeira.PagaEm, primeira.ValorPago), (segunda.PagaEm, segunda.ValorPago));
        Assert.Equal(4500m, pf.Carteira.Saldo);
        Assert.Single(_banco.Saida.Eventos);
    }

    /// <summary>Depois do adiantamento, a compra vai para a sequência 2, que se paga pelo <c>?sequencia</c> (FR-018, FR-019).</summary>
    [Fact]
    public async Task Sequencia_ResolvidaNoPagamento()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao(saldo: 5000m);
        ComprarELancar(cartao, 500m);
        var chave = Guid.NewGuid();
        Assert.True((await PagarAsync(pf, chave: chave)).Sucesso);
        var segunda = ComprarELancar(cartao, 80m);
        Assert.Equal(2, segunda.Sequencia);

        Assert.Equal(ErrosFatura.NaoDisponivel, Assert.Single((await PagarAsync(pf)).Erros)); // a 1 já está paga
        Assert.Equal(ErrosFatura.NaoEncontrada, Assert.Single((await PagarAsync(pf, sequencia: "3")).Erros));
        Assert.Equal(ErrosIdempotencia.Divergente, Assert.Single((await PagarAsync(pf, chave: chave, sequencia: "2")).Erros));
        Assert.Equal("sequencia", Assert.Single((await PagarAsync(pf, sequencia: "0")).Erros).Campo);
        var paga = (await PagarAsync(pf, sequencia: "2")).Valor;

        Assert.Equal(((short)2, (decimal?)80m, true), (paga.Sequencia, paga.ValorPago, paga.Adiantada));
        Assert.Equal(4420m, pf.Carteira.Saldo);
    }

    [Fact]
    public async Task Vencida_CobraJuros_ELimiteLiberadoSemOsJuros()
    {
        var (pf, cartao) = ComFaturaDisponivel();
        Dia(20);

        var fatura = (await PagarAsync(pf)).Valor;

        Assert.Equal((10, 50m, 1050m), (fatura.DiasAtraso, fatura.Juros, fatura.ValorPago));
        Assert.Equal(3950m, pf.Carteira.Saldo);
        Assert.Equal(1000m, LiberadoNaBandeira()); // sem os juros
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.faturas.pagamentos" && m.Tags["vencida"] == "True");
    }

    [Fact]
    public async Task SaldoInsuficiente_NadaGravado()
    {
        var (pf, cartao) = ComFaturaDisponivel(saldo: 999.99m);

        Assert.Equal(ErrosFatura.SaldoInsuficiente, Assert.Single((await PagarAsync(pf)).Erros));
        Assert.Equal(999.99m, pf.Carteira.Saldo);
        Assert.Empty(_banco.Saida.Eventos);
        Assert.Empty(_banco.Lancamentos);
        Assert.Equal(1, _banco.Desfeitas);
    }

    [Fact]
    public async Task Erros_DoContrato()
    {
        var semCartao = _banco.CriarPf();
        var (pf, _) = ComFaturaDisponivel();

        Assert.Equal([Entradas.CampoChave, "competencia"], (await _banco.PagarFatura().ExecutarAsync(new PagarFaturaComando(pf.Id, "x", null), Ct)).Erros.Select(e => e.Campo));
        Assert.Equal(ErrosCartao.NaoEncontrado, Assert.Single((await PagarAsync(semCartao)).Erros));
        Assert.Equal(ErrosFatura.NaoEncontrada, Assert.Single((await PagarAsync(pf, "2026-11")).Erros));
        Assert.Equal(ErrosFatura.NaoDisponivel, Assert.Single((await PagarAsync(pf, "2027-01")).Erros)); // ciclo atual sem compras
        await PagarAsync(pf);
        Assert.Equal(ErrosFatura.NaoDisponivel, Assert.Single((await PagarAsync(pf)).Erros));
    }

    [Fact]
    public async Task MesmaChave_DevolveOOriginal_EOutraCompetenciaDiverge()
    {
        var (pf, _) = ComFaturaDisponivel();
        var chave = Guid.NewGuid();
        await PagarAsync(pf, chave: chave);

        Assert.Equal(SituacaoFatura.Paga, (await PagarAsync(pf, chave: chave)).Valor.Situacao);
        Assert.Equal(ErrosIdempotencia.Divergente, Assert.Single((await PagarAsync(pf, "2027-01", chave)).Erros));
        Assert.Equal(4000m, pf.Carteira.Saldo);
        Assert.Single(_banco.Lancamentos);
    }

    [Fact]
    public async Task FalhaInesperada_Desfaz()
    {
        var (pf, _) = ComFaturaDisponivel();
        _banco.FalharAoBloquear = pf.Carteira.Id.Valor;

        await Assert.ThrowsAsync<InvalidOperationException>(() => PagarAsync(pf));

        Assert.Equal(1, _banco.Desfeitas);
    }

    [Fact]
    public async Task Listar_IncluiOCicloAtual_EObterDetalha()
    {
        var (pf, _) = ComFaturaDisponivel();
        var listar = new ListarFaturas(_banco, _banco, new MonitorDeOpcoes<Bank.Modulos.Cartoes.Application.Cartoes.CartoesOptions>(_banco.Opcoes), _banco.Calendario, _banco.Relogio);

        var lista = (await listar.ExecutarAsync(new ListarFaturasConsulta(pf.Id, null, null), Ct)).Valor;
        Assert.Equal(["2027-01", "2026-12"], lista.Itens.Select(f => f.Competencia.ToString()));
        Assert.Equal((null, 1000m), (lista.Itens[0].ValorAPagar, lista.Itens[1].ValorAPagar));
        Assert.Equal("pagina", Assert.Single((await listar.ExecutarAsync(new ListarFaturasConsulta(pf.Id, "0", null), Ct)).Erros).Campo);
        Assert.Equal(ErrosCartao.NaoEncontrado, Assert.Single((await listar.ExecutarAsync(new ListarFaturasConsulta(_banco.CriarPf().Id, null, null), Ct)).Erros));

        var obter = _banco.ObterFatura();
        Assert.Single((await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "2026-12"), Ct)).Valor.Lancamentos);
        Assert.Equal(0m, (await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "2027-01"), Ct)).Valor.Total);
        Assert.Equal(ErrosFatura.NaoEncontrada, Assert.Single((await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "2026-10"), Ct)).Erros));
        Assert.Equal("competencia", Assert.Single((await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "x"), Ct)).Erros).Campo);
    }
}
