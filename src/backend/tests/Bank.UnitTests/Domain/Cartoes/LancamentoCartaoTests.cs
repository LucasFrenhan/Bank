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
}
