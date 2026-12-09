using Bank.Modulos.Cartoes.Domain;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>Opções de parcelamento de um valor (specs/026-parcelamento-compras, FR-007; research R3; SC-003).</summary>
public class OpcoesParcelamentoTests
{
    [Fact]
    public void AbaixoDeSessenta_SoAVista()
    {
        var opcoes = OpcoesParcelamento.Para(59.99m);

        Assert.Equal(1, Assert.Single(opcoes).Parcelas);
        Assert.Equal(1, OpcoesParcelamento.MaximoPara(59.99m));
    }

    [Fact]
    public void TrezentosESessenta_De1A12_SemJuros()
    {
        var opcoes = OpcoesParcelamento.Para(360.00m);

        Assert.Equal(Enumerable.Range(1, 12), opcoes.Select(o => o.Parcelas));
        Assert.All(opcoes, o => Assert.Equal(0m, o.JurosPercentual));
    }

    [Fact]
    public void DezMil_De1A24_ComJurosAcimaDe12()
    {
        var opcoes = OpcoesParcelamento.Para(10_000.00m);

        Assert.Equal(Enumerable.Range(1, 24), opcoes.Select(o => o.Parcelas));
        Assert.Equal(2m, opcoes[12].JurosPercentual);
        Assert.Equal(24m, opcoes[23].JurosPercentual);
        Assert.Equal(12_400.00m, opcoes[23].Total);
    }

    [Theory]
    [InlineData(59.99)]
    [InlineData(300.00)]
    [InlineData(1000.00)]
    [InlineData(450.25)]
    public void CadaOpcao_IgualAoPlanoDoPagamento(decimal valor)
    {
        foreach (var opcao in OpcoesParcelamento.Para(valor))
        {
            Assert.Equal(PlanoParcelamento.Criar(valor, opcao.Parcelas).Valor, opcao);
        }
    }
}
