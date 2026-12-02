using Bandeira.Api.Infrastructure.Seguranca;
using Microsoft.Extensions.Options;

namespace Bandeira.Tests.Infraestrutura;

/// <summary>Impressão do número (T015, R3): HMAC determinístico, dependente da chave, sem o número.</summary>
public class ImpressaoNumeroTests
{
    private const string Numero = "4000123412341234";

    private static ImpressaoNumero Com(string chave) =>
        new(Options.Create(new ChaveImpressaoOptions { ChaveImpressao = chave }));

    [Fact]
    public void EhDeterministica()
    {
        var impressao = Com(new string('a', 32));

        Assert.Equal(impressao.Calcular(Numero), impressao.Calcular(Numero));
        Assert.Equal(64, impressao.Calcular(Numero).Length);
    }

    [Fact]
    public void MudaComAChave() =>
        Assert.NotEqual(Com(new string('a', 32)).Calcular(Numero), Com(new string('b', 32)).Calcular(Numero));

    [Fact]
    public void NuncaContemONumero()
    {
        var impressao = Com(new string('a', 32)).Calcular(Numero);

        Assert.DoesNotContain(Numero, impressao, StringComparison.Ordinal);
        Assert.DoesNotContain(Numero[^8..], impressao, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("curta-demais")]
    public void ChaveCurta_FalhaNaValidacao(string chave) =>
        Assert.True(new ValidarChaveImpressao().Validate(null, new ChaveImpressaoOptions { ChaveImpressao = chave }).Failed);
}
