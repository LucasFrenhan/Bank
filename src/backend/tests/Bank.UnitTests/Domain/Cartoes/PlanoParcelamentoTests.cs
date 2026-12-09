using System.Globalization;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>Cálculo das parcelas (specs/026-parcelamento-compras, FR-002 a FR-005; research R3; SC-001, SC-002).</summary>
public class PlanoParcelamentoTests
{
    [Fact]
    public void Cem_Em3x_PrimeiraLevaOCentavo()
    {
        var plano = PlanoParcelamento.Criar(100.00m, 3).Valor;

        Assert.Equal((0m, 100.00m, 33.34m, 33.33m), (plano.JurosPercentual, plano.Total, plano.ValorPrimeiraParcela, plano.ValorDemaisParcelas));
        Assert.Equal([33.34m, 33.33m, 33.33m], Enumerable.Range(1, 3).Select(plano.ValorDaParcela));
    }

    [Fact]
    public void Trezentos_E_Sessenta_Em12x_SemJuros()
    {
        var plano = PlanoParcelamento.Criar(360.00m, 12).Valor;

        Assert.Equal((0m, 360.00m, 30.00m, 30.00m), (plano.JurosPercentual, plano.Total, plano.ValorPrimeiraParcela, plano.ValorDemaisParcelas));
    }

    [Fact]
    public void Mil_Em14x_Juros4Porcento()
    {
        var plano = PlanoParcelamento.Criar(1000.00m, 14).Valor;

        Assert.Equal((4m, 1040.00m, 74.36m, 74.28m), (plano.JurosPercentual, plano.Total, plano.ValorPrimeiraParcela, plano.ValorDemaisParcelas));
        Assert.Equal(1040.00m, Enumerable.Range(1, 14).Sum(plano.ValorDaParcela));
    }

    [Fact]
    public void Mil_Em18x_ComoNoContrato()
    {
        var plano = PlanoParcelamento.Criar(1000.00m, 18).Valor;

        Assert.Equal((12m, 1120.00m, 62.26m, 62.22m), (plano.JurosPercentual, plano.Total, plano.ValorPrimeiraParcela, plano.ValorDemaisParcelas));
    }

    [Fact]
    public void Juros_ArredondamentoBancario_9005_Vira_900()
    {
        var plano = PlanoParcelamento.Criar(450.25m, 13).Valor;

        Assert.Equal((2m, 459.25m), (plano.JurosPercentual, plano.Total));
    }

    [Theory]
    [InlineData("1000.25", "1020.25")] // juros 20,005 → 20,00 (par)
    [InlineData("1000.75", "1020.77")] // juros 20,015 → 20,02 (par)
    public void Juros_ToEven_Explicito(string valor, string total) =>
        Assert.Equal(Decimal(total), PlanoParcelamento.Criar(Decimal(valor), 13).Valor.Total);

    [Fact]
    public void Sessenta_Em2x_DuasDeTrinta()
    {
        var plano = PlanoParcelamento.Criar(60.00m, 2).Valor;

        Assert.Equal((30.00m, 30.00m), (plano.ValorPrimeiraParcela, plano.ValorDemaisParcelas));
    }

    [Fact]
    public void CinquentaENoveENoventaENove_Em2x_ErroNoCampoParcelas()
    {
        var erro = Assert.Single(PlanoParcelamento.Criar(59.99m, 2).Erros);

        Assert.Equal((TipoErro.Validacao, PlanoParcelamento.Campo), (erro.Tipo, erro.Campo));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    [InlineData(-1)]
    public void ForaDe1A24_Mensagem(int parcelas)
    {
        var erro = Assert.Single(PlanoParcelamento.Criar(1000.00m, parcelas).Erros);

        Assert.Equal((PlanoParcelamento.Campo, "Escolha de 1 a 24 parcelas."), (erro.Campo, erro.Mensagem));
    }

    [Theory]
    [InlineData("50.00", 2, 1)]
    [InlineData("100.00", 4, 3)]
    [InlineData("1000.00", 24, 24)]
    public void AbaixoDaParcelaMinima_MensagemComOMaximo(string valor, int parcelas, int maximo)
    {
        var resultado = PlanoParcelamento.Criar(Decimal(valor), parcelas);
        if (parcelas == maximo)
        {
            Assert.True(resultado.Sucesso);
            return;
        }

        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(
            (PlanoParcelamento.Campo, $"Neste valor, o máximo é {maximo} parcela(s) de pelo menos R$ 30,00."),
            (erro.Campo, erro.Mensagem));
    }

    [Fact]
    public void AVista_SempreValida()
    {
        var plano = PlanoParcelamento.Criar(0.01m, 1).Valor;

        Assert.Equal((1, 0m, 0.01m, 0.01m, 0.01m), (plano.Parcelas, plano.JurosPercentual, plano.Total, plano.ValorPrimeiraParcela, plano.ValorDemaisParcelas));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void ValorDaParcela_ForaDoPlano_Lanca(int numero) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanoParcelamento.Criar(100.00m, 3).Valor.ValorDaParcela(numero));

    [Fact]
    public void ValorNaoPositivo_Lanca() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanoParcelamento.Criar(0m, 1));

    /// <summary>
    /// Varredura exaustiva (R3, SC-001, SC-002): de R$ 0,01 a R$ 1.000,00 e de 1 a 24 parcelas, a soma é o total, a 1ª
    /// parcela é a maior, nenhuma fica abaixo de R$ 30,00 e o máximo válido é o das opções.
    /// </summary>
    [Fact]
    public void Varredura_DeUmCentavoAMilReais()
    {
        for (var centavos = 1; centavos <= 100_000; centavos++)
        {
            var valor = centavos / 100m;
            var maximo = 0;
            for (var n = 1; n <= PlanoParcelamento.MaximoParcelas; n++)
            {
                var resultado = PlanoParcelamento.Criar(valor, n);
                if (!resultado.Sucesso)
                {
                    Assert.True(n > 1, $"{valor} em 1x deveria valer");
                    continue;
                }

                var plano = resultado.Valor;
                maximo = n;
                var soma = plano.ValorPrimeiraParcela + (plano.ValorDemaisParcelas * (n - 1));
                if (soma != plano.Total || plano.ValorPrimeiraParcela < plano.ValorDemaisParcelas
                    || (n > 1 && plano.ValorDemaisParcelas < PlanoParcelamento.ParcelaMinima)
                    || decimal.Round(plano.ValorDemaisParcelas, 2) != plano.ValorDemaisParcelas)
                {
                    Assert.Fail($"{valor} em {n}x: total {plano.Total}, 1ª {plano.ValorPrimeiraParcela}, demais {plano.ValorDemaisParcelas}");
                }
            }

            var opcoes = OpcoesParcelamento.Para(valor);
            if (opcoes[^1].Parcelas != maximo || OpcoesParcelamento.MaximoPara(valor) != maximo)
            {
                Assert.Fail($"{valor}: máximo {maximo}, opções até {opcoes[^1].Parcelas}");
            }
        }
    }

    /// <summary>Quando a parcela fica abaixo do mínimo, o plano é recusado; a base é o que decide.</summary>
    [Fact]
    public void Varredura_InvalidoSoQuandoABaseFicaAbaixoDoMinimo()
    {
        foreach (var valor in new[] { 59.99m, 60.00m, 89.99m, 90.00m, 359.99m, 360.00m, 999.99m })
        {
            for (var n = 2; n <= PlanoParcelamento.MaximoParcelas; n++)
            {
                var juros = Math.Max(0, n - PlanoParcelamento.ParcelasSemJuros) * PlanoParcelamento.JurosPorParcelaAcimaPercentual;
                var total = valor + Math.Round(valor * juros / 100, 2, MidpointRounding.ToEven);
                var base_ = Math.Truncate(total * 100 / n) / 100;
                Assert.Equal(base_ >= PlanoParcelamento.ParcelaMinima, PlanoParcelamento.Criar(valor, n).Sucesso);
            }
        }
    }

    private static decimal Decimal(string texto) => decimal.Parse(texto, CultureInfo.InvariantCulture);
}
