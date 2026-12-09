using Bank.Modulos.Cartoes.Domain;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>Competência da parcela N (specs/026-parcelamento-compras, FR-009).</summary>
public class CompetenciaFaturaTests
{
    [Theory]
    [InlineData("2026-12", 0, "2026-12")]
    [InlineData("2026-12", 1, "2027-01")]
    [InlineData("2026-12", 23, "2028-11")]
    [InlineData("2027-01", 11, "2027-12")]
    public void Somar(string competencia, int meses, string esperada) =>
        Assert.Equal(esperada, CompetenciaFatura.Criar(competencia).Valor.Somar(meses).ToString());
}
