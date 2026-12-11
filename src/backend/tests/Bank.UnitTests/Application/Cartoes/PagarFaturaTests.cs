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

    private Task<Bank.SharedKernel.Resultado<DetalheFatura>> PagarAsync(UsuarioComCarteira pf, string competencia = "2026-12", Guid? chave = null, string? sequencia = null) =>
        _banco.PagarFatura().ExecutarAsync(new PagarFaturaComando(pf.Id, competencia, (chave ?? Guid.NewGuid()).ToString(), sequencia), Ct);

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
