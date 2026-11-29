using Bank.SharedKernel;

namespace Bank.UnitTests.SharedKernel;

/// <summary>
/// FR-004 da spec 006: ≥ 0,01, até 2 casas, dentro de numeric(18,2). A regra saiu de Transferências para o Shared Kernel
/// (specs/020-modulo-transferencias, FR-017; research R3).
/// </summary>
public class ValorMonetarioTests
{
    public static TheoryData<decimal> Validos() => [0.01m, 150.50m, 300m, 9_999_999_999_999_999.99m];

    public static TheoryData<decimal> Invalidos() => [0m, -1m, 0.009m, 10.005m, 10_000_000_000_000_000m];

    [Theory]
    [MemberData(nameof(Validos))]
    public void Criar_ValorValido_Aceita(decimal valor)
    {
        var resultado = ValorMonetario.Criar(valor);

        Assert.True(resultado.Sucesso);
        Assert.Equal(valor, resultado.Valor.Valor);
    }

    [Theory]
    [MemberData(nameof(Invalidos))]
    public void Criar_ValorInvalido_ErroNoCampoValor(decimal valor)
    {
        Assert.Equal("valor", Assert.Single(ValorMonetario.Criar(valor).Erros).Campo);
    }

    [Fact]
    public void Criar_Ausente_ErroNoCampoValor()
    {
        Assert.Equal("valor", Assert.Single(ValorMonetario.Criar(null).Erros).Campo);
    }
}
