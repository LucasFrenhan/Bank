using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Domain;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>Opções de parcelamento do cartão (specs/026-parcelamento-compras, US2; FR-007, FR-007a; T044).</summary>
public sealed class ConsultarOpcoesParcelamentoTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task OpcoesIguaisAsDoDomain_ComAMarcaAcimaDoDisponivel()
    {
        var (pf, _, _) = _banco.CriarPfComCartao(limite: 1100m);

        var resultado = (await new ConsultarOpcoesParcelamento(_banco).ExecutarAsync(pf.Id, "1000.00", Ct)).Valor;

        Assert.Equal((1000.00m, 1100m), (resultado.Valor, resultado.LimiteDisponivel));
        Assert.Equal(OpcoesParcelamento.Para(1000.00m), resultado.Opcoes.Select(o => o.Plano));
        Assert.All(resultado.Opcoes, o => Assert.Equal(o.Plano.Parcelas >= 18, o.AcimaDoLimiteDisponivel)); // 17x = 1.100,00; 18x = 1.120,00
    }

    [Fact]
    public async Task SemCopiaDoLimite_NuloETodasDentro()
    {
        var (pf, _, _) = _banco.CriarPfComCartao(limite: 100m, ativo: false);

        var resultado = (await new ConsultarOpcoesParcelamento(_banco).ExecutarAsync(pf.Id, "1000.00", Ct)).Valor;

        Assert.Null(resultado.LimiteDisponivel);
        Assert.All(resultado.Opcoes, o => Assert.False(o.AcimaDoLimiteDisponivel));
    }

    [Fact]
    public async Task SemCartao_NaoEncontrado()
    {
        var pf = _banco.CriarPf();

        var resultado = await new ConsultarOpcoesParcelamento(_banco).ExecutarAsync(pf.Id, "10.00", Ct);

        Assert.Equal(ErrosCartao.NaoEncontrado, Assert.Single(resultado.Erros));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10.001")]
    [InlineData("abc")]
    public async Task ValorInvalido_ErroNoCampoValor(string? valor)
    {
        var (pf, _, _) = _banco.CriarPfComCartao();

        var resultado = await new ConsultarOpcoesParcelamento(_banco).ExecutarAsync(pf.Id, valor, Ct);

        Assert.Equal("valor", Assert.Single(resultado.Erros).Campo);
    }
}
