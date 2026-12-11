using Bank.Modulos.Cartoes.Domain;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>
/// Apuração dos créditos de estorno no fechamento (specs/027-pagamento-parcial-estorno, FR-016, FR-017, FR-018a; research
/// R3, R4; T053): a sobra sai dos créditos mais novos e entra na fatura seguinte com o lançamento de origem; o crédito
/// quita os juros antes do principal e só a parte de principal libera limite.
/// </summary>
public class ApuracaoCreditosTests
{
    private static readonly DateTimeOffset Agora = CartoesDeTeste.Agora;

    [Fact]
    public void CreditosMaioresQueDebitos_SobraVaiParaASeguinte_FaturaZeradaPodeSerEncerrada()
    {
        var cartao = CartoesDeTeste.Cartao();
        var (fatura, seguinte) = (AplicacaoEstornoTests.Abrir(cartao, 2026, 12), AplicacaoEstornoTests.Abrir(cartao, 2027, 1));
        AplicacaoEstornoTests.Comprar(cartao, PlanoParcelamento.AVista(100m), fatura);
        var antigo = Creditar(cartao, fatura, 80m, Agora);
        var novo = Creditar(cartao, fatura, 50m, Agora.AddMinutes(1));

        var resultado = ApuracaoCreditos.Apurar(fatura, [antigo, novo], seguinte, Agora);

        Assert.Equal((100m, 100m), (resultado.CreditoUsado, resultado.ValorLiberado));
        Assert.Equal(
            [(TipoLancamentoFatura.CreditoTransferido, fatura.Id, 30m), (TipoLancamentoFatura.CreditoEstorno, seguinte.Id, -30m)],
            resultado.Lancamentos.Select(l => (l.Tipo, l.FaturaId, l.Valor)));
        Assert.All(resultado.Lancamentos, l => Assert.Equal(novo.Id, l.LancamentoOrigemId));
        Assert.All(resultado.Lancamentos, l => Assert.Equal((novo.CompraId, novo.EstornoId), (l.CompraId, l.EstornoId)));
        Assert.Equal((0m, 0m), (fatura.Total, ApuracaoCreditos.Sobra(fatura)));
        Assert.Equal(30m, seguinte.Creditos);

        fatura.Encerrar(new DateOnly(2026, 12, 8), Agora);
        Assert.Equal(SituacaoFatura.Encerrada, fatura.Situacao(new DateOnly(2026, 12, 8)));
    }

    [Fact]
    public void SobraMaiorQueOCreditoMaisNovo_UsaOsAnterioresDoMaisNovoParaOMaisAntigo()
    {
        var cartao = CartoesDeTeste.Cartao();
        var (fatura, seguinte) = (AplicacaoEstornoTests.Abrir(cartao, 2026, 12), AplicacaoEstornoTests.Abrir(cartao, 2027, 1));
        AplicacaoEstornoTests.Comprar(cartao, PlanoParcelamento.AVista(20m), fatura);
        var antigo = Creditar(cartao, fatura, 80m, Agora);
        var novo = Creditar(cartao, fatura, 50m, Agora.AddMinutes(1));

        var resultado = ApuracaoCreditos.Apurar(fatura, [antigo, novo], seguinte, Agora);

        // Os débitos (20) são cobertos pelo crédito mais antigo; a sobra (110) sai do mais novo inteiro e de 60 do antigo.
        Assert.Equal(
            [(novo.Id, 50m), (antigo.Id, 60m)],
            resultado.Lancamentos.Where(l => l.Tipo == TipoLancamentoFatura.CreditoTransferido).Select(l => (l.LancamentoOrigemId!.Value, l.Valor)));
        Assert.Equal((20m, 20m), (resultado.CreditoUsado, resultado.ValorLiberado));
        Assert.Equal(110m, seguinte.Creditos);
        Assert.Equal(0m, fatura.Total);
    }

    [Fact]
    public void CreditoQuitaJurosAntesDoPrincipal_SoOPrincipalLibera()
    {
        var cartao = CartoesDeTeste.Cartao();
        var anterior = AplicacaoEstornoTests.Abrir(cartao, 2026, 12);
        AplicacaoEstornoTests.Comprar(cartao, PlanoParcelamento.AVista(100m), anterior);
        anterior.Liberar(new DateOnly(2026, 12, 8), Agora);
        Assert.True(anterior.Pagar(new DateOnly(2026, 12, 9), 15m, Guid.NewGuid(), Agora, valor: 30m).Sucesso);
        var fatura = AplicacaoEstornoTests.Abrir(cartao, 2027, 1);
        anterior.LancarRestante(fatura, 15m, new DateOnly(2026, 12, 9), Agora);
        Assert.True(fatura.JurosLancados > 0);
        var juros = fatura.JurosLancados;
        var credito = Creditar(cartao, fatura, 50m, Agora);

        Assert.Equal(0m, fatura.JurosNoTotal);
        var resultado = ApuracaoCreditos.Apurar(fatura, [credito], null, Agora);

        Assert.Empty(resultado.Lancamentos);
        Assert.Equal((50m, 50m - juros), (resultado.CreditoUsado, resultado.ValorLiberado));
    }

    [Fact]
    public void SemCreditos_ApuracaoVazia()
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = AplicacaoEstornoTests.Abrir(cartao, 2026, 12);
        AplicacaoEstornoTests.Comprar(cartao, PlanoParcelamento.AVista(100m), fatura);

        Assert.Same(ResultadoApuracao.Vazia, ApuracaoCreditos.Apurar(fatura, [], null, Agora));
    }

    [Fact]
    public void Invalidos_Lancam()
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = AplicacaoEstornoTests.Abrir(cartao, 2026, 12);
        var credito = Creditar(cartao, fatura, 50m, Agora);

        Assert.Throws<InvalidOperationException>(() => ApuracaoCreditos.Apurar(fatura, [], null, Agora));
        Assert.Throws<ArgumentNullException>(() => ApuracaoCreditos.Apurar(fatura, [credito], null, Agora));
        Assert.Throws<ArgumentException>(() => ApuracaoCreditos.Apurar(fatura, [credito], fatura, Agora));
        Assert.Throws<ArgumentException>(() => ApuracaoCreditos.Apurar(AplicacaoEstornoTests.Abrir(cartao, 2027, 1), [credito], null, Agora));
    }

    /// <summary>Crédito de estorno de <paramref name="valor"/> numa compra de outra fatura (já paga) do mesmo cartão.</summary>
    private static LancamentoFatura Creditar(Cartao cartao, Fatura destino, decimal valor, DateTimeOffset em)
    {
        var origem = AplicacaoEstornoTests.Abrir(cartao, 2026, 11);
        var (_, parcelas) = AplicacaoEstornoTests.Comprar(cartao, PlanoParcelamento.AVista(valor), origem);
        return destino.Registrar(LancamentoFatura.CreditoEstorno(destino, parcelas[0].Lancamento, EstornoId.Novo(em), em));
    }
}
