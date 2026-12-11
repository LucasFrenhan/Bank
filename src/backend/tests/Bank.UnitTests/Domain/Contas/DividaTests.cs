using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Carteiras;

namespace Bank.UnitTests.Domain.Contas;

/// <summary>Dívida da carteira (specs/027-pagamento-parcial-estorno, FR-020, FR-020a; research R9; data-model §3; T045).</summary>
public class DividaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 11, 13, 0, 0, TimeSpan.Zero);

    private static Divida Nova(decimal valor = 146.00m) =>
        Divida.Registrar(CarteiraId.Novo(Agora), TipoOrigem.Estorno, OrigemId.Novo(Agora), valor, Agora);

    [Fact]
    public void Registrar_RestanteIgualAoOriginal_Aberta()
    {
        var divida = Nova();

        Assert.Equal((146.00m, 146.00m, false, (DateTimeOffset?)null), (divida.ValorOriginal, divida.ValorRestante, divida.Quitada, divida.QuitadaEm));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.001")]
    public void Registrar_ValorInvalido_Recusado(string valor) =>
        Assert.ThrowsAny<ArgumentException>(() => Nova(decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void PagamentoParcial_ReduzORestante_SemQuitar()
    {
        var divida = Nova();

        var pagamento = divida.Pagar(46.00m, Agora.AddDays(1));

        Assert.Equal((100.00m, false, (DateTimeOffset?)null), (divida.ValorRestante, divida.Quitada, divida.QuitadaEm));
        Assert.Equal((divida.Id, 46.00m, Agora.AddDays(1)), (pagamento.DividaId, pagamento.Valor, pagamento.PagoEm));
    }

    [Fact]
    public void PagamentoDoRestante_Quita_ComAData()
    {
        var divida = Nova();
        divida.Pagar(46.00m, Agora);

        divida.Pagar(100.00m, Agora.AddDays(2));

        Assert.Equal((0m, true, (DateTimeOffset?)Agora.AddDays(2)), (divida.ValorRestante, divida.Quitada, divida.QuitadaEm));
    }

    [Theory]
    [InlineData("146.01")]
    [InlineData("0")]
    public void Pagar_AcimaDoRestanteOuZero_Recusado(string valor)
    {
        var divida = Nova();

        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => divida.Pagar(decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture), Agora));
        Assert.Equal(146.00m, divida.ValorRestante);
    }
}
