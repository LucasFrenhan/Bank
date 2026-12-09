using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>Compra com o plano de parcelamento (specs/026-parcelamento-compras, data-model §3 e §4).</summary>
public class CompraCartaoTests
{
    private static readonly DateTimeOffset Agora = CartoesDeTeste.Agora;

    [Fact]
    public void Parcelada_GuardaParcelasJurosETotal()
    {
        var plano = PlanoParcelamento.Criar(1000.00m, 14).Valor;

        var (autorizacao, compra) = Comprar(plano);

        Assert.Equal((1000.00m, 14, 4m, 1040.00m), (compra.Valor, compra.Parcelas, compra.JurosPercentual, compra.Total));
        Assert.Equal((1000.00m, 14, 1040.00m), (autorizacao.Valor, autorizacao.Parcelas, autorizacao.Total));
    }

    [Fact]
    public void AVista_UmaParcelaSemJuros()
    {
        var (autorizacao, compra) = Comprar(PlanoParcelamento.AVista(299.90m));

        Assert.Equal((299.90m, 1, 0m, 299.90m), (compra.Valor, compra.Parcelas, compra.JurosPercentual, compra.Total));
        Assert.Equal((1, 299.90m), (autorizacao.Parcelas, autorizacao.Total));
    }

    [Fact]
    public void Recusa_GuardaAQuantidadePedida()
    {
        var recusa = AutorizacaoCartao.Recusar(
            ReferenciaCobranca.De(Guid.NewGuid()), PlanoParcelamento.Criar(300.00m, 3).Valor, Bank.Modulos.Identidade.Contratos.UsuarioId.Novo(Agora),
            null, CartoesDeTeste.Numero, MotivoRecusa.CartaoNaoAutorizado, Guid.NewGuid(), Agora);

        Assert.Equal((300.00m, 3, 300.00m), (recusa.Valor, recusa.Parcelas, recusa.Total));
    }

    private static (AutorizacaoCartao Autorizacao, CompraCartao Compra) Comprar(PlanoParcelamento plano)
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = CartoesDeTeste.Fatura(cartao);
        var autorizacao = AutorizacaoCartao.Aprovar(
            ReferenciaCobranca.De(Guid.NewGuid()), plano, cartao, Guid.NewGuid(), AutorizacaoBandeiraId.De(Guid.NewGuid()), "A1B2C3", Agora);
        return (autorizacao, CompraCartao.De(autorizacao, autorizacao.CobrancaId, "Pedido", plano, fatura, "Loja", CartoesDeTeste.Hoje, Agora));
    }
}
