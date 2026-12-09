namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Planos válidos de um valor, de 1 até o máximo (specs/026-parcelamento-compras, FR-007; research R3).</summary>
internal static class OpcoesParcelamento
{
    public static IReadOnlyList<PlanoParcelamento> Para(decimal valor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);
        return [.. Enumerable.Range(1, PlanoParcelamento.MaximoParcelas)
            .Select(n => PlanoParcelamento.Calcular(valor, n))
            .Where(p => p.Valido)];
    }

    /// <summary>Maior quantidade válida para o valor (1 se só à vista).</summary>
    public static int MaximoPara(decimal valor) => Para(valor)[^1].Parcelas;
}
