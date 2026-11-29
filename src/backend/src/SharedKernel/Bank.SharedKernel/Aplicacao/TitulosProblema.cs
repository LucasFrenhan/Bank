using System.Collections.Frozen;

namespace Bank.SharedKernel.Aplicacao;

/// <summary>
/// Títulos de ProblemDetails por código de erro (constituição, Princípio III). Cada contexto publica os títulos dos
/// códigos que podem sair dele; o kernel só guarda e combina (specs/018-modulo-identidade, research R10).
/// </summary>
public sealed class TitulosProblema
{
    private readonly FrozenDictionary<string, string> _titulos;

    public TitulosProblema(IReadOnlyDictionary<string, string> titulos)
    {
        ArgumentNullException.ThrowIfNull(titulos);
        _titulos = titulos.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Título do código, ou <c>null</c> se nenhum contexto o publicou.</summary>
    public string? Obter(string codigo) => _titulos.GetValueOrDefault(codigo);

    /// <summary>União dos dois conjuntos; um código repetido é erro de programação.</summary>
    public TitulosProblema Combinar(TitulosProblema outros)
    {
        ArgumentNullException.ThrowIfNull(outros);

        var combinados = new Dictionary<string, string>(_titulos, StringComparer.Ordinal);
        foreach (var (codigo, titulo) in outros._titulos)
        {
            if (!combinados.TryAdd(codigo, titulo))
            {
                throw new ArgumentException($"O código de erro '{codigo}' já tem título.", nameof(outros));
            }
        }

        return new TitulosProblema(combinados);
    }
}
