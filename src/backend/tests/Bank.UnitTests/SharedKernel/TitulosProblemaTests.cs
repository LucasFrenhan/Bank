using Bank.SharedKernel.Aplicacao;

namespace Bank.UnitTests.SharedKernel;

/// <summary>Títulos de ProblemDetails publicados por contexto (specs/018-modulo-identidade, research R10).</summary>
public class TitulosProblemaTests
{
    private static readonly TitulosProblema Um = new(new Dictionary<string, string> { ["a"] = "Título A" });
    private static readonly TitulosProblema Outro = new(new Dictionary<string, string> { ["b"] = "Título B" });

    [Fact]
    public void Obter_DevolveOTituloOuNulo()
    {
        Assert.Equal("Título A", Um.Obter("a"));
        Assert.Null(Um.Obter("b"));
    }

    [Fact]
    public void Combinar_UneOsDoisConjuntos()
    {
        var combinados = Um.Combinar(Outro);

        Assert.Equal("Título A", combinados.Obter("a"));
        Assert.Equal("Título B", combinados.Obter("b"));
    }

    [Fact]
    public void Combinar_ComCodigoRepetido_Lanca() =>
        Assert.Throws<ArgumentException>(() => Um.Combinar(new TitulosProblema(new Dictionary<string, string> { ["a"] = "Outro" })));
}
