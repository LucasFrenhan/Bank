namespace Bandeira.Tests.Apoio;

/// <summary>Relógio do sistema até ser ajustado (como o <c>RelogioAjustavel</c> dos testes do Bank, sem referenciá-lo).</summary>
public sealed class RelogioAjustavel : TimeProvider
{
    public DateTimeOffset? Agora { get; set; }

    public override DateTimeOffset GetUtcNow() => Agora ?? System.GetUtcNow();

    /// <summary>Avança a partir de agora (ou do valor já ajustado).</summary>
    public void Avancar(TimeSpan tempo) => Agora = GetUtcNow() + tempo;
}
