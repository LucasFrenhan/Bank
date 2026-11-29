using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Carteiras;

namespace Bank.UnitTests.Domain.Contas;

/// <summary>
/// Lançamento de uma movimentação (specs/019-modulo-contas, FR-015; research R3 e R4): o tipo de origem é derivado do tipo
/// do lançamento, e a abertura não tem origem nem é movimentação. Sucede LancamentoOrigemTests, das fases da origem.
/// </summary>
public class LancamentoMovimentacaoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 17, 18, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(TipoLancamento.Transferencia, TipoOrigem.Transferencia, DirecaoLancamento.Saida)]
    [InlineData(TipoLancamento.Transferencia, TipoOrigem.Transferencia, DirecaoLancamento.Entrada)]
    [InlineData(TipoLancamento.PagamentoFatura, TipoOrigem.Fatura, DirecaoLancamento.Saida)]
    [InlineData(TipoLancamento.LiquidacaoRecebivel, TipoOrigem.Recebivel, DirecaoLancamento.Entrada)]
    [InlineData(TipoLancamento.AntecipacaoRecebivel, TipoOrigem.Recebivel, DirecaoLancamento.Entrada)]
    public void DeMovimentacao_RegistraOrigemDerivadaDoTipo(TipoLancamento tipo, TipoOrigem origem, DirecaoLancamento direcao)
    {
        var carteira = CarteiraId.Novo(Agora);
        var operacao = OrigemId.De(Guid.CreateVersion7());

        var lancamento = Lancamento.DeMovimentacao(new Movimentacao(carteira, 4.5m, tipo, operacao, "Almoço", Agora), direcao);

        Assert.Equal((carteira, tipo, direcao, 4.50m, "Almoço", Agora), (lancamento.CarteiraId, lancamento.Tipo, lancamento.Direcao, lancamento.Valor, lancamento.Descricao, lancamento.CriadoEm));
        Assert.Equal((origem, operacao), (lancamento.TipoOrigem!.Value, lancamento.OrigemId!.Value));
        Assert.Equal(7, lancamento.Id.Valor.Version);
    }

    [Fact]
    public void Abertura_SemOrigem()
    {
        var abertura = Lancamento.Abertura(CarteiraId.Novo(Agora), 10m, Agora);

        Assert.Equal((null as TipoOrigem?, null as OrigemId?), (abertura.TipoOrigem, abertura.OrigemId));
    }

    [Fact]
    public void DeMovimentacao_Abertura_ErroDeProgramacao()
    {
        var movimentacao = new Movimentacao(CarteiraId.Novo(Agora), 1m, TipoLancamento.Abertura, OrigemId.De(Guid.CreateVersion7()), null, Agora);

        Assert.Throws<ArgumentException>(() => Lancamento.DeMovimentacao(movimentacao, DirecaoLancamento.Entrada));
    }
}
