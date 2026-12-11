using System.Globalization;
using Bank.Modulos.Cartoes.Domain;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>
/// Mínimo, juros e principal do pagamento parcial (specs/027-pagamento-parcial-estorno, US1; FR-001 a FR-007; research R2;
/// T016, T017).
/// </summary>
public class QuitacaoFaturaTests
{
    [Theory]
    [InlineData("1000.00", "0", "300.00")]
    [InlineData("333.33", "0", "100.00")] // 99,999 → teto ao centavo
    [InlineData("805.00", "0", "241.50")] // US1 cenário 7
    [InlineData("1000.00", "20.00", "306.00")] // US1 cenário 10: vencida
    [InlineData("0.01", "0", "0.01")]
    public void Minimo_TetoDe30PorCentoDoValorAPagar(string total, string atraso, string minimo) =>
        Assert.Equal(D(minimo), Quitacao(D(total), jurosAtraso: D(atraso)).Minimo);

    [Fact]
    public void Pagar300De1000_Restante700_Liberado300()
    {
        var partilha = Quitacao(1000m).Partilhar(300m);

        Assert.Equal((300m, 0m, 300m, 700m, 0m), (partilha.Pago, partilha.JurosQuitados, partilha.ValorLiberado, partilha.Restante, partilha.JurosNoRestante));
        Assert.True(partilha.Parcial);
        Assert.Equal(105.00m, QuitacaoFatura.JurosDoRestante(partilha.Restante, 15m));
    }

    [Fact]
    public void JurosLancados_QuitadosPrimeiro()
    {
        // US1 cenário 8: total 805 com 105 de juros; paga 300 → 105 de juros, 195 liberados, restante 505 sem juros.
        var partilha = Quitacao(805m, jurosNoTotal: 105m).Partilhar(300m);

        Assert.Equal((105m, 195m, 505m, 0m), (partilha.JurosQuitados, partilha.ValorLiberado, partilha.Restante, partilha.JurosNoRestante));
        Assert.Equal(75.75m, QuitacaoFatura.JurosDoRestante(505m, 15m));
    }

    [Fact]
    public void PagamentoMenorQueOsJuros_NaoLibera_JurosVaoNoRestante()
    {
        var partilha = Quitacao(805m, jurosNoTotal: 105m).Partilhar(100m);

        Assert.Equal((100m, 0m, 705m, 5m), (partilha.JurosQuitados, partilha.ValorLiberado, partilha.Restante, partilha.JurosNoRestante));
    }

    [Fact]
    public void Total_LiberaOPrincipalInteiro()
    {
        // US1 cenário 9: paga 805 → 700 liberados.
        var partilha = Quitacao(805m, jurosNoTotal: 105m).Partilhar(805m);

        Assert.Equal((105m, 700m, 0m), (partilha.JurosQuitados, partilha.ValorLiberado, partilha.Restante));
        Assert.False(partilha.Parcial);
    }

    [Fact]
    public void JurosDeAtraso_EntramNosJurosDevidosENoAPagar()
    {
        // US1 cenário 11: 1000 + 20 de atraso; paga 306 → 20 de juros, 286 liberados, restante 714 e juros de 107,10.
        var quitacao = Quitacao(1000m, jurosAtraso: 20m);
        var partilha = quitacao.Partilhar(306m);

        Assert.Equal((1020m, 20m), (quitacao.APagar, quitacao.JurosDevidos));
        Assert.Equal((20m, 286m, 714m, 0m), (partilha.JurosQuitados, partilha.ValorLiberado, partilha.Restante, partilha.JurosNoRestante));
        Assert.Equal(107.10m, QuitacaoFatura.JurosDoRestante(714m, 15m));
    }

    [Fact]
    public void Credito_QuitaJurosAntesDoPrincipal()
    {
        // Saldo anterior 700 e juros 105, com crédito de 50: restam 55 de juros, e pagar 755 libera só os 700 (FR-016).
        var agora = Application.Cartoes.CartoesDeTeste.Agora;
        var cartao = Application.Cartoes.CartoesDeTeste.Cartao();
        var origem = Application.Cartoes.CartoesDeTeste.Fatura(cartao);
        var compra = Application.Cartoes.CartoesDeTeste.Pagar(Application.Cartoes.CartoesDeTeste.Cobranca(50m), cartao, origem).Compra;
        var parcela = origem.Lancar(compra, 1, 50m, agora);
        var fatura = Fatura.Abrir(cartao.Id, CompetenciaFatura.DoMes(origem.Competencia).Somar(1), 1, agora);
        fatura.Registrar(LancamentoFatura.SaldoAnterior(fatura, origem, 700m, 0m, Application.Cartoes.CartoesDeTeste.Hoje, agora));
        fatura.Registrar(LancamentoFatura.JurosSaldoAnterior(fatura, origem, 105m, 15m, Application.Cartoes.CartoesDeTeste.Hoje, agora));
        fatura.Registrar(LancamentoFatura.CreditoEstorno(fatura, parcela, EstornoId.Novo(agora), agora));

        var quitacao = fatura.Quitacao(Application.Cartoes.CartoesDeTeste.Hoje, 15m, 30m);

        Assert.Equal((755m, 55m, 55m), (fatura.Total, fatura.JurosNoTotal, quitacao.JurosDevidos));
        Assert.Equal(700m, quitacao.Partilhar(755m).ValorLiberado);
    }

    [Theory]
    [InlineData("0.03", "0.00")] // 0,03 × 15% = 0,0045
    [InlineData("0.10", "0.02")] // 0,015 → par: 0,02
    [InlineData("0.30", "0.04")] // 0,045 → par: 0,04
    [InlineData("0.70", "0.10")] // 0,105 → par: 0,10
    [InlineData("700.00", "105.00")]
    public void JurosDoRestante_ArredondamentoBancario(string restante, string juros) =>
        Assert.Equal(D(juros), QuitacaoFatura.JurosDoRestante(D(restante), 15m));

    [Theory]
    [InlineData("299.99", "abaixo")]
    [InlineData("1000.01", "acima")]
    [InlineData("300.001", "casas")]
    [InlineData("0", "zero")]
    [InlineData("-1", "zero")]
    public void ValorInvalido_ErroNoCampoValor(string valor, string caso)
    {
        var erro = Assert.Single(Quitacao(1000m).Validar(D(valor)).Erros);

        Assert.Equal((Bank.SharedKernel.Erro.CodigoValidacao, "valor"), (erro.Codigo, erro.Campo));
        Assert.False(string.IsNullOrWhiteSpace(caso));
    }

    [Theory]
    [InlineData("300.00")]
    [InlineData("1000.00")]
    [InlineData("654.32")]
    public void ValorValido_DoMinimoAoTotal(string valor) => Assert.Equal(D(valor), Quitacao(1000m).Validar(D(valor)).Valor);

    /// <summary>SC-001: para todo total e pagamento válido, as somas fecham e o principal nunca passa do que não é juros.</summary>
    [Fact]
    public void Varredura_SomasFecham()
    {
        for (var total = 0.01m; total <= 2000.00m; total += 0.37m)
        {
            foreach (var jurosNoTotal in new[] { 0m, decimal.Round(total / 7m, 2) })
            {
                var quitacao = Quitacao(total, jurosNoTotal: jurosNoTotal);
                var passo = Math.Max(0.01m, decimal.Round((quitacao.APagar - quitacao.Minimo) / 9m, 2));
                for (var i = 0; i < 10; i++)
                {
                    var pago = Math.Min(quitacao.APagar, quitacao.Minimo + (passo * i));
                    Assert.True(quitacao.Validar(pago).Sucesso, $"total {total}, pago {pago}");
                    var p = quitacao.Partilhar(pago);

                    Assert.True(p.Pago >= quitacao.Minimo);
                    Assert.Equal(p.Pago, p.JurosQuitados + p.ValorLiberado);
                    Assert.Equal(quitacao.APagar, p.Restante + p.Pago);
                    Assert.True(p.ValorLiberado <= total - jurosNoTotal, $"total {total}, pago {pago}");
                    Assert.True(p.JurosNoRestante >= 0 && p.JurosNoRestante <= p.Restante);
                }
            }
        }
    }

    private static QuitacaoFatura Quitacao(decimal total, decimal jurosNoTotal = 0m, decimal jurosAtraso = 0m) =>
        new(total, jurosNoTotal, jurosAtraso, jurosAtraso > 0 ? 4 : 0, 30m);

    private static decimal D(string texto) => decimal.Parse(texto, CultureInfo.InvariantCulture);
}
