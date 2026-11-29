using Bank.Modulos.Transferencias.Domain;

namespace Bank.UnitTests.Domain.Transferencias;

/// <summary>Descrição opcional da transferência (spec 006): espaços removidos, vazia → nula, até 200 caracteres.</summary>
public class DescricaoTransferenciaTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("  Almoço  ", "Almoço")]
    public void Descricao_Normaliza(string? entrada, string? esperado)
    {
        Assert.Equal(esperado, DescricaoTransferencia.Normalizar(entrada).Valor);
    }

    [Fact]
    public void Descricao_ComMaisDe200Caracteres_Rejeita()
    {
        Assert.True(DescricaoTransferencia.Normalizar(new string('a', 200)).Sucesso);
        Assert.Equal("descricao", Assert.Single(DescricaoTransferencia.Normalizar(new string('a', 201)).Erros).Campo);
    }
}
