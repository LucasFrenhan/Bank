using Bandeira.Api.Domain;

namespace Bandeira.Tests.Dominio;

/// <summary>Regras do cartão na bandeira (T012; data-model §2).</summary>
public class CartaoBandeiraTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);

    internal static CartaoBandeira Novo(decimal total = 1000.00m, decimal utilizado = 0.00m, params FaturaEmissorId[] atrasadas) =>
        CartaoBandeira.Registrar(
            CartaoBandeiraId.Novo(Agora), "bank", Guid.NewGuid(), "hash", "impressao", "1234", Rede.Visa, "11/31",
            total, utilizado, atrasadas, Agora);

    [Theory]
    [InlineData("4000123412341234", "visa")]
    [InlineData("5000123412341234", "mastercard")]
    public void Rede_DerivadaDoPrimeiroDigito(string numero, string esperada) => Assert.Equal(esperada, Redes.DoNumero(numero)!.Value.Codigo());

    [Theory]
    [InlineData("3000123412341234")]
    [InlineData("")]
    [InlineData(null)]
    public void Rede_DesconhecidaEhNula(string? numero) => Assert.Null(Redes.DoNumero(numero));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void LimiteTotal_PrecisaSerPositivo(decimal total) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Novo(total));

    [Fact]
    public void Registro_ComecaNaVersao1_DisponivelEhTotalMenosUtilizado()
    {
        var cartao = Novo(2000.00m, 300.00m);

        Assert.Equal(1, cartao.VersaoLimite);
        Assert.Equal(1700.00m, cartao.LimiteDisponivel);
        Assert.Equal(EstadoCartaoBandeira.Ativo, cartao.Estado);
        Assert.False(cartao.Inadimplente);
    }

    [Fact]
    public void Registro_ComFaturasEmAtraso_DeixaOCartaoInadimplente()
    {
        var cartao = Novo(2000.00m, 300.00m, FaturaEmissorId.De(Guid.NewGuid()));

        Assert.True(cartao.Inadimplente);
    }

    [Fact]
    public void VersaoLimite_SoAumenta_ACadaMudancaDoUtilizado()
    {
        var cartao = Novo();

        cartao.Reservar(100.00m);
        Assert.Equal(2, cartao.VersaoLimite);
        cartao.Liberar(40.00m);
        Assert.Equal(3, cartao.VersaoLimite);
        cartao.Consumir(10.00m);
        Assert.Equal(4, cartao.VersaoLimite);
        Assert.Equal(70.00m, cartao.LimiteUtilizado);
    }

    [Fact]
    public void Liberar_AcimaDoUtilizado_Falha()
    {
        var cartao = Novo(1000.00m, 100.00m);

        Assert.Throws<InvalidOperationException>(() => cartao.Liberar(100.01m));
    }

    [Fact]
    public void Inadimplencia_MarcadaUmaVez_ESaiComOPagamento()
    {
        var cartao = Novo();
        var fatura = FaturaEmissorId.De(Guid.NewGuid());

        Assert.True(cartao.MarcarInadimplencia(fatura, Agora));
        Assert.False(cartao.MarcarInadimplencia(fatura, Agora));
        Assert.True(cartao.Inadimplente);

        cartao.RemoverInadimplencia(fatura);
        Assert.False(cartao.Inadimplente);
    }

    /// <summary>Pagamento que só quitou juros (specs/027-pagamento-parcial-estorno, FR-007; T021).</summary>
    [Fact]
    public void PagamentoFatura_ValorZero_Aceito_NegativoNao()
    {
        var cartao = Novo(2000.00m, 800.00m);
        var fatura = FaturaEmissorId.De(Guid.NewGuid());

        var pagamento = new PagamentoFatura(cartao.Id, fatura, 0.00m, Agora);

        Assert.Equal(0.00m, pagamento.ValorLiberado);
        Assert.Throws<ArgumentOutOfRangeException>(() => new PagamentoFatura(cartao.Id, fatura, -0.01m, Agora));
    }

    /// <summary>Liberação de limite (specs/027-pagamento-parcial-estorno, research R4; T035): só valor positivo.</summary>
    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    public void LiberacaoLimite_ValorNaoPositivo_Recusado(string valor) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new LiberacaoLimite(
            CartaoBandeiraId.Novo(DateTimeOffset.UtcNow), LiberacaoEmissorId.De(Guid.NewGuid()),
            decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture), DateTimeOffset.UtcNow));
}
