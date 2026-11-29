using Bank.SharedKernel.Aplicacao;

namespace Bank.UnitTests.SharedKernel;

/// <summary>Resultado da unidade de trabalho genérica (specs/018-modulo-identidade, research R1).</summary>
public class ConfirmacaoTests
{
    [Fact]
    public void Ok_EhSucessoSemRestricao()
    {
        Assert.True(Confirmacao.Ok.Sucesso);
        Assert.Null(Confirmacao.Ok.Restricao);
    }

    [Fact]
    public void Duplicidade_GuardaANomeDaRestricao()
    {
        var confirmacao = Confirmacao.Duplicidade("ux_teste");

        Assert.False(confirmacao.Sucesso);
        Assert.Equal("ux_teste", confirmacao.Restricao);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public void Duplicidade_SemNome_Lanca(string? restricao) =>
        Assert.ThrowsAny<ArgumentException>(() => Confirmacao.Duplicidade(restricao!));
}
