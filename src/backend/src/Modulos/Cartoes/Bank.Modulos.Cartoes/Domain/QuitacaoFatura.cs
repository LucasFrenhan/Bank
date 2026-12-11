using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Quanto se paga de uma fatura num dia e como o pagamento se divide entre juros e principal
/// (specs/027-pagamento-parcial-estorno, FR-001 a FR-007; research R2):
/// <list type="bullet">
/// <item><c>jurosDevidos</c> = juros no total (saldo anterior e juros dele, menos o que o crédito já quitou) + juros de atraso;</item>
/// <item><c>aPagar</c> = total + juros de atraso; <c>minimo</c> = teto ao centavo de <c>aPagar × percentual</c>;</item>
/// <item>o pagamento quita primeiro os juros; o resto é o principal, que libera limite;</item>
/// <item>o restante vai para a fatura seguinte com juros de um mês (<c>ToEven</c>).</item>
/// </list>
/// </summary>
internal sealed record QuitacaoFatura(decimal Total, decimal JurosNoTotal, decimal JurosAtraso, int DiasAtraso, decimal MinimoPercentual)
{
    public const string Campo = "valor";

    public decimal APagar => Total + JurosAtraso;

    public decimal JurosDevidos => JurosNoTotal + JurosAtraso;

    /// <summary>Teto ao centavo de <see cref="APagar"/> × <see cref="MinimoPercentual"/>, nunca acima do valor a pagar.</summary>
    public decimal Minimo => Math.Min(APagar, Math.Ceiling(APagar * MinimoPercentual) / 100m + 0.00m);

    /// <summary>Do mínimo ao valor a pagar, com até 2 casas; erros no campo <c>valor</c>.</summary>
    public Resultado<decimal> Validar(decimal valor)
    {
        if (valor <= 0)
        {
            return Falha("Informe um valor maior que zero.");
        }

        if (!Dinheiro.TemAteDuasCasas(valor))
        {
            return Falha("Use no máximo 2 casas decimais.");
        }

        if (valor < Minimo)
        {
            return Falha($"O valor mínimo é R$ {Reais(Minimo)}.");
        }

        if (valor > APagar)
        {
            return Falha($"O valor passa do total a pagar (R$ {Reais(APagar)}).");
        }

        return Resultado.Ok(Dinheiro.NormalizarEscala(valor));
    }

    /// <summary>Como <paramref name="pago"/> se divide; o valor já validado.</summary>
    public PartilhaPagamento Partilhar(decimal pago)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pago);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pago, APagar);
        var jurosQuitados = Math.Min(pago, JurosDevidos);
        return new PartilhaPagamento(
            pago,
            Dinheiro.NormalizarEscala(jurosQuitados),
            Dinheiro.NormalizarEscala(pago - jurosQuitados),
            Dinheiro.NormalizarEscala(APagar - pago),
            Dinheiro.NormalizarEscala(JurosDevidos - jurosQuitados));
    }

    /// <summary>Juros de um mês sobre o restante: <c>restante × taxa</c>, 2 casas, arredondamento bancário (FR-005).</summary>
    public static decimal JurosDoRestante(decimal restante, decimal taxaPercentual) =>
        decimal.Round(restante * taxaPercentual / 100m, 2, MidpointRounding.ToEven) + 0.00m;

    /// <summary>Formato brasileiro sem depender da cultura do processo (globalização invariante).</summary>
    private static readonly System.Globalization.NumberFormatInfo Formato = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = ".",
    };

    private static string Reais(decimal valor) => valor.ToString("#,##0.00", Formato);

    private static Resultado<decimal> Falha(string mensagem) => Resultado.Falha<decimal>(Erro.Validacao(Campo, mensagem));
}

/// <summary>
/// Divisão de um pagamento: juros quitados primeiro, o principal (valor liberado), o restante e a parte dele que ainda
/// é juros (vai no saldo anterior, sem nunca liberar limite).
/// </summary>
internal sealed record PartilhaPagamento(decimal Pago, decimal JurosQuitados, decimal ValorLiberado, decimal Restante, decimal JurosNoRestante)
{
    public bool Parcial => Restante > 0;
}
