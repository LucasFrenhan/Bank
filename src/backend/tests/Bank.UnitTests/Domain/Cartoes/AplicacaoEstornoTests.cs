using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>
/// Aplicação do estorno aprovado nas faturas (specs/027-pagamento-parcial-estorno, FR-015, FR-016, SC-002; research R3;
/// T052): parcela em fatura aberta é abatida na própria fatura; parcela em fatura paga vira crédito na fatura do ciclo de
/// hoje; a soma dos lançamentos é −total da compra com juros e nenhum total fica negativo.
/// </summary>
public class AplicacaoEstornoTests
{
    private static readonly DateTimeOffset Agora = CartoesDeTeste.Agora;

    [Fact]
    public void AVista_EmFaturaAberta_EstornoNegativoNaMesmaFatura()
    {
        var cartao = CartoesDeTeste.Cartao();
        var (compra, parcelas) = Comprar(cartao, PlanoParcelamento.AVista(120m), Abrir(cartao, 2026, 12));
        var estorno = Aprovado(compra);
        var hoje = new DateOnly(2026, 11, 30);

        Assert.False(AplicacaoEstorno.PrecisaDaFaturaDeHoje(parcelas, hoje));
        var resultado = AplicacaoEstorno.Aplicar(estorno, parcelas, null, hoje, Agora);

        var lancamento = Assert.Single(resultado.Lancamentos);
        Assert.Equal((TipoLancamentoFatura.Estorno, -120m, parcelas[0].Fatura.Id, estorno.Id), (lancamento.Tipo, lancamento.Valor, lancamento.FaturaId, lancamento.EstornoId));
        Assert.Equal((compra.Id, compra.Estabelecimento, compra.DataCompra), (lancamento.CompraId, lancamento.Estabelecimento, lancamento.DataCompra));
        Assert.Equal(120m, resultado.ValorAbatido);
        Assert.Equal((0m, 0m, 0m), (parcelas[0].Fatura.Debitos, parcelas[0].Fatura.Creditos, parcelas[0].Fatura.Total));
    }

    [Fact]
    public void TresVezes_PrimeiraEmFaturaPaga_CreditoNaFaturaDeHojeEAbatimentoDasDemais()
    {
        var cartao = CartoesDeTeste.Cartao();
        var faturas = new[] { Abrir(cartao, 2026, 12), Abrir(cartao, 2027, 1), Abrir(cartao, 2027, 2) };
        var (compra, parcelas) = Comprar(cartao, PlanoParcelamento.Criar(300m, 3).Valor, faturas);
        faturas[0].Liberar(new DateOnly(2026, 12, 8), Agora);
        Assert.True(faturas[0].Pagar(new DateOnly(2026, 12, 9), 0m, Guid.NewGuid(), Agora).Sucesso);
        var hoje = new DateOnly(2026, 12, 9); // ciclo de hoje: 2027-01
        var estorno = Aprovado(compra);

        Assert.True(AplicacaoEstorno.PrecisaDaFaturaDeHoje(parcelas, hoje));
        var resultado = AplicacaoEstorno.Aplicar(estorno, parcelas, faturas[1], hoje, Agora);

        Assert.Equal(
            [(TipoLancamentoFatura.CreditoEstorno, faturas[1].Id, (short)1), (TipoLancamentoFatura.Estorno, faturas[1].Id, (short)2), (TipoLancamentoFatura.Estorno, faturas[2].Id, (short)3)],
            resultado.Lancamentos.Select(l => (l.Tipo, l.FaturaId, l.NumeroParcela)));
        Assert.Equal(-compra.Total, resultado.Lancamentos.Sum(l => l.Valor));
        Assert.Equal(200m, resultado.ValorAbatido); // o crédito só libera limite na apuração (R4)
        Assert.Equal((0m, 100m, 0m), (faturas[1].Debitos, faturas[1].Creditos, faturas[1].Total));
        Assert.Equal(0m, faturas[2].Total);
        Assert.All(faturas, f => Assert.True(f.Total >= 0));
        Assert.Equal(100m, ApuracaoCreditos.Sobra(faturas[1]));
    }

    [Fact]
    public void ComJuros_SomaDosLancamentosEMenosOTotalDaCompra()
    {
        var cartao = CartoesDeTeste.Cartao(limite: 50_000m);
        var faturas = Enumerable.Range(0, 13).Select(i => Abrir(cartao, 2026, 12, i)).ToArray();
        var plano = PlanoParcelamento.Criar(1300m, 13).Valor;
        var (compra, parcelas) = Comprar(cartao, plano, faturas);
        Assert.True(compra.Total > compra.Valor);

        var resultado = AplicacaoEstorno.Aplicar(Aprovado(compra), parcelas, null, new DateOnly(2026, 11, 30), Agora);

        Assert.Equal(13, resultado.Lancamentos.Count);
        Assert.Equal(-compra.Total, resultado.Lancamentos.Sum(l => l.Valor));
        Assert.Equal(compra.Total, resultado.ValorAbatido);
        Assert.All(faturas, f => Assert.Equal(0m, f.Total));
    }

    [Fact]
    public void ParcelaEmFaturaFechada_ViraCreditoNaFaturaDeHoje()
    {
        var cartao = CartoesDeTeste.Cartao();
        var faturas = new[] { Abrir(cartao, 2026, 12), Abrir(cartao, 2027, 1) };
        var (compra, parcelas) = Comprar(cartao, PlanoParcelamento.AVista(80m), faturas[0]);
        var hoje = new DateOnly(2026, 12, 8); // fechada e ainda não liberada

        var lancamento = Assert.Single(AplicacaoEstorno.Aplicar(Aprovado(compra), parcelas, faturas[1], hoje, Agora).Lancamentos);

        Assert.Equal((TipoLancamentoFatura.CreditoEstorno, faturas[1].Id), (lancamento.Tipo, lancamento.FaturaId));
        Assert.Equal(80m, faturas[0].Total);
    }

    [Fact]
    public void Invalidos_Lancam()
    {
        var cartao = CartoesDeTeste.Cartao();
        var faturas = new[] { Abrir(cartao, 2026, 12), Abrir(cartao, 2027, 1) };
        var (compra, parcelas) = Comprar(cartao, PlanoParcelamento.Criar(300m, 2).Valor, faturas);
        var hoje = new DateOnly(2026, 11, 30);

        Assert.Throws<InvalidOperationException>(() => AplicacaoEstorno.Aplicar(Estorno.PeloCobrador(compra, Guid.NewGuid(), Agora), parcelas, null, hoje, Agora));
        Assert.Throws<InvalidOperationException>(() => AplicacaoEstorno.Aplicar(Aprovado(compra), [parcelas[0]], null, hoje, Agora));
        Assert.Throws<ArgumentException>(() => AplicacaoEstorno.Aplicar(Aprovado(compra), [], null, hoje, Agora));

        faturas[0].Liberar(new DateOnly(2026, 12, 8), Agora);
        Assert.Throws<ArgumentNullException>(() => AplicacaoEstorno.Aplicar(Aprovado(compra), parcelas, null, new DateOnly(2026, 12, 9), Agora));
    }

    internal static Fatura Abrir(Cartao cartao, int ano, int mes, int somar = 0) =>
        Fatura.Abrir(cartao.Id, CompetenciaFatura.DoMes(new DateOnly(ano, mes, 1)).Somar(somar), 1, Agora);

    /// <summary>Compra com uma parcela lançada em cada fatura, na ordem.</summary>
    internal static (CompraCartao Compra, IReadOnlyList<ParcelaEstornada> Parcelas) Comprar(Cartao cartao, PlanoParcelamento plano, params Fatura[] faturas)
    {
        var cobranca = ReferenciaCobranca.Novo(Agora);
        var autorizacao = AutorizacaoCartao.Aprovar(cobranca, plano, cartao, Guid.NewGuid(), AutorizacaoBandeiraId.De(Guid.NewGuid()), "A1B2C3", Agora);
        var compra = CompraCartao.De(autorizacao, cobranca, "Pedido", plano, faturas[0], "Loja", new DateOnly(2026, 11, 24), Agora);
        var parcelas = Enumerable.Range(1, plano.Parcelas)
            .Select(n => new ParcelaEstornada(faturas[n - 1], faturas[n - 1].Lancar(compra, n, plano.ValorDaParcela(n), Agora)))
            .ToList();
        return (compra, parcelas);
    }

    internal static Estorno Aprovado(CompraCartao compra) => Estorno.PelaBandeira(compra, EstornoBandeiraId.De(Guid.NewGuid()), Agora, Agora);
}
