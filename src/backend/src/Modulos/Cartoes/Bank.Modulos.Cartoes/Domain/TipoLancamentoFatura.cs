namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Tipo do lançamento da fatura (specs/027-pagamento-parcial-estorno, research R2, R3; data-model §1). Gravado pelo
/// nome.
/// </summary>
internal enum TipoLancamentoFatura
{
    /// <summary>Parcela de uma compra (positivo).</summary>
    Compra = 1,

    /// <summary>Restante de um pagamento parcial (positivo); <c>ValorJuros</c> é a parte que já era juros.</summary>
    SaldoAnterior = 2,

    /// <summary>Juros do mês sobre o saldo anterior (positivo, todo juros), com a taxa.</summary>
    JurosSaldoAnterior = 3,

    /// <summary>Abatimento de uma parcela estornada na própria fatura aberta (negativo, reduz os débitos).</summary>
    Estorno = 4,

    /// <summary>Crédito de estorno (negativo, soma em valor absoluto nos créditos).</summary>
    CreditoEstorno = 5,

    /// <summary>Sobra de crédito levada à fatura seguinte (positivo, sai desta fatura).</summary>
    CreditoTransferido = 6,
}
