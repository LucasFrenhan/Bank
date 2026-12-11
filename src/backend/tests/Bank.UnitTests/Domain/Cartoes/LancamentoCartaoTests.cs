using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>
/// Movimentações da carteira por fatura e recebível (specs/014-cartao-credito-cobrancas, FR-034; research R14), pedidas a
/// Contas desde a specs/019-modulo-contas (research R6): os valores, as descrições e a origem são os dos lançamentos de
/// antes.
/// </summary>
public class LancamentoCartaoTests
{
    private static readonly DateTimeOffset Agora = CartoesDeTeste.Agora;

    [Fact]
    public void PagamentoFatura_SaidaPeloValorPagoComJuros()
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = CartoesDeTeste.Fatura(cartao);
        fatura.LancarAVista(CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(1000m), cartao, fatura).Compra, Agora);
        fatura.Liberar(new DateOnly(2026, 12, 8), Agora);
        var carteira = CarteiraId.Novo(Agora);
        Assert.Throws<InvalidOperationException>(() => fatura.DebitoDoPagamento(carteira, Agora));
        fatura.Pagar(new DateOnly(2026, 12, 20), 15m, Guid.NewGuid(), Agora);

        var movimentacao = fatura.DebitoDoPagamento(carteira, Agora);

        Assert.Equal((TipoLancamento.PagamentoFatura, 1050.00m, "Pagamento da fatura 12/2026"),
            (movimentacao.Tipo, movimentacao.Valor, movimentacao.Descricao));
        Assert.Equal((carteira, OrigemId.De(fatura.Id.Valor), Agora), (movimentacao.CarteiraId, movimentacao.OrigemId, movimentacao.Em));
    }

    [Fact]
    public void Recebivel_LiquidadoEAntecipado_EntradaPeloLiquido()
    {
        var liquidado = Recebivel.Criar(CartoesDeTeste.Cobranca(), CartoesDeTeste.Hoje, Agora);
        Assert.Throws<InvalidOperationException>(() => liquidado.CreditoNaCarteira("Café", Agora));
        liquidado.Liquidar(liquidado.DataPrevista, Agora);
        var antecipado = Recebivel.Criar(CartoesDeTeste.Cobranca(), CartoesDeTeste.Hoje, Agora);
        antecipado.Antecipar(CartoesDeTeste.Hoje, Guid.NewGuid(), Agora);

        var l = liquidado.CreditoNaCarteira("Café", Agora);
        var a = antecipado.CreditoNaCarteira("Café", Agora);

        Assert.Equal((TipoLancamento.LiquidacaoRecebivel, 299.90m, "Recebimento: Café"), (l.Tipo, l.Valor, l.Descricao));
        Assert.Equal((TipoLancamento.AntecipacaoRecebivel, 293.90m, "Antecipação: Café"), (a.Tipo, a.Valor, a.Descricao));
        Assert.Equal((liquidado.CarteiraId, OrigemId.De(liquidado.Id.Valor)), (l.CarteiraId, l.OrigemId));
    }

    [Fact]
    public void Recebivel_DescricaoTruncadaEm200()
    {
        var recebivel = Recebivel.Criar(CartoesDeTeste.Cobranca(), CartoesDeTeste.Hoje, Agora);
        recebivel.Liquidar(recebivel.DataPrevista, Agora);

        var descricao = recebivel.CreditoNaCarteira(new string('x', 200), Agora).Descricao!;

        Assert.Equal(200, descricao.Length);
        Assert.StartsWith("Recebimento: x", descricao, StringComparison.Ordinal);
    }

    /// <summary>Regras de cada tipo de lançamento da fatura (specs/027-pagamento-parcial-estorno, data-model §1; T004).</summary>
    [Fact]
    public void LancamentoFatura_Compra_ExigeCompraEValorPositivo()
    {
        var (fatura, compra, _) = FaturaComCompra(100m);

        var lancamento = fatura.LancarAVista(compra, Agora);

        Assert.Equal((TipoLancamentoFatura.Compra, compra.Id, 0m), (lancamento.Tipo, lancamento.CompraId, lancamento.ValorJuros));
        Assert.Null(lancamento.EstornoId);
        Assert.Throws<ArgumentOutOfRangeException>(() => fatura.Lancar(compra, 1, 0m, Agora));
    }

    [Fact]
    public void LancamentoFatura_SaldoAnteriorEJuros_ExigemFaturaDeOrigem_SemCompra()
    {
        var (origem, _, _) = FaturaComCompra(1000m);
        var destino = Seguinte(origem);

        var saldo = LancamentoFatura.SaldoAnterior(destino, origem, 700m, 5m, CartoesDeTeste.Hoje, Agora);
        var juros = LancamentoFatura.JurosSaldoAnterior(destino, origem, 105m, 15m, CartoesDeTeste.Hoje, Agora);

        Assert.Equal((TipoLancamentoFatura.SaldoAnterior, origem.Id, 700m, 5m), (saldo.Tipo, saldo.FaturaOrigemId, saldo.Valor, saldo.ValorJuros));
        Assert.Equal((TipoLancamentoFatura.JurosSaldoAnterior, origem.Id, 105m, 105m, 15m), (juros.Tipo, juros.FaturaOrigemId, juros.Valor, juros.ValorJuros, juros.TaxaPercentual));
        Assert.Null(saldo.CompraId);
        Assert.Null(saldo.TaxaPercentual);
        Assert.Null(juros.CompraId);
        Assert.Equal((LancamentoFatura.EstabelecimentoBanco, "Saldo anterior da fatura 12/2026"), (saldo.Estabelecimento, saldo.Descricao));
        Assert.Equal("Juros do saldo anterior da fatura 12/2026", juros.Descricao);
        Assert.Throws<ArgumentOutOfRangeException>(() => LancamentoFatura.SaldoAnterior(destino, origem, 0m, 0m, CartoesDeTeste.Hoje, Agora));
        Assert.Throws<ArgumentOutOfRangeException>(() => LancamentoFatura.SaldoAnterior(destino, origem, 10m, 10.01m, CartoesDeTeste.Hoje, Agora));
        Assert.Throws<ArgumentOutOfRangeException>(() => LancamentoFatura.SaldoAnterior(destino, origem, 10m, -0.01m, CartoesDeTeste.Hoje, Agora));
        Assert.Throws<ArgumentOutOfRangeException>(() => LancamentoFatura.JurosSaldoAnterior(destino, origem, -1m, 15m, CartoesDeTeste.Hoje, Agora));
        Assert.Throws<ArgumentException>(() => LancamentoFatura.JurosSaldoAnterior(destino, origem, 1m, -1m, CartoesDeTeste.Hoje, Agora));
    }

    [Fact]
    public void LancamentoFatura_EstornoECredito_ExigemEstornoEValorNegativo()
    {
        var (fatura, compra, _) = FaturaComCompra(100m);
        var parcela = fatura.LancarAVista(compra, Agora);
        var estorno = EstornoId.Novo(Agora);
        var seguinte = Seguinte(fatura);

        var abatimento = LancamentoFatura.Estorno(fatura, parcela, estorno, Agora);
        var credito = LancamentoFatura.CreditoEstorno(seguinte, parcela, estorno, Agora);

        Assert.Equal((TipoLancamentoFatura.Estorno, -100m, estorno, compra.Id), (abatimento.Tipo, abatimento.Valor, abatimento.EstornoId, abatimento.CompraId));
        Assert.Equal((TipoLancamentoFatura.CreditoEstorno, -100m, estorno, seguinte.Id), (credito.Tipo, credito.Valor, credito.EstornoId, credito.FaturaId));
        Assert.Equal((parcela.Estabelecimento, parcela.Descricao, parcela.DataCompra), (credito.Estabelecimento, credito.Descricao, credito.DataCompra));
        Assert.True(abatimento.Credito && credito.Credito);
        Assert.Throws<ArgumentException>(() => LancamentoFatura.Estorno(seguinte, credito, estorno, Agora)); // só de parcela de compra
    }

    [Fact]
    public void LancamentoFatura_CreditoTransferido_ExigeOCreditoDeOrigemEValorPositivo()
    {
        var (fatura, compra, _) = FaturaComCompra(100m);
        var parcela = fatura.LancarAVista(compra, Agora);
        var seguinte = Seguinte(fatura);
        var credito = LancamentoFatura.CreditoEstorno(seguinte, parcela, EstornoId.Novo(Agora), Agora);
        var depois = Seguinte(seguinte);

        var transferido = LancamentoFatura.CreditoTransferido(seguinte, credito, 40m, Agora);
        var recebido = LancamentoFatura.CreditoRecebido(depois, credito, 40m, Agora);

        Assert.Equal((TipoLancamentoFatura.CreditoTransferido, 40m, credito.Id, credito.EstornoId), (transferido.Tipo, transferido.Valor, transferido.LancamentoOrigemId, transferido.EstornoId));
        Assert.Equal((TipoLancamentoFatura.CreditoEstorno, -40m, credito.Id, depois.Id), (recebido.Tipo, recebido.Valor, recebido.LancamentoOrigemId, recebido.FaturaId));
        Assert.Throws<ArgumentOutOfRangeException>(() => LancamentoFatura.CreditoTransferido(seguinte, credito, 0m, Agora));
        Assert.Throws<ArgumentOutOfRangeException>(() => LancamentoFatura.CreditoTransferido(seguinte, credito, 100.01m, Agora));
        Assert.Throws<ArgumentException>(() => LancamentoFatura.CreditoTransferido(depois, credito, 10m, Agora)); // de outra fatura
        Assert.Throws<ArgumentException>(() => LancamentoFatura.CreditoTransferido(fatura, parcela, 10m, Agora)); // não é crédito
    }

    private static (Fatura Fatura, CompraCartao Compra, Cartao Cartao) FaturaComCompra(decimal valor)
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = CartoesDeTeste.Fatura(cartao, new DateOnly(2026, 12, 1));
        var compra = CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(valor), cartao, fatura, new DateOnly(2026, 12, 1)).Compra;
        return (fatura, compra, cartao);
    }

    private static Fatura Seguinte(Fatura fatura) =>
        Fatura.Abrir(fatura.CartaoId, CompetenciaFatura.DoMes(fatura.Competencia).Somar(1), 1, Agora);
}
