namespace Bank.Modulos.Contas.Contratos;

/// <summary>Tipo de um lançamento do razão; exposto como texto nas colunas e no extrato (specs/006, specs/014).</summary>
public enum TipoLancamento
{
    Abertura = 1,
    Transferencia = 2,

    /// <summary>Saída: pagamento de fatura do cartão (specs/014-cartao-credito-cobrancas, FR-028).</summary>
    PagamentoFatura = 3,

    /// <summary>Entrada: recebível pago ao lojista na data prevista (spec 014, FR-031).</summary>
    LiquidacaoRecebivel = 4,

    /// <summary>Entrada: recebível antecipado, líquido da taxa (spec 014, FR-032).</summary>
    AntecipacaoRecebivel = 5,

    /// <summary>Saída: o cobrador devolve o que recebeu por uma compra estornada (specs/027-pagamento-parcial-estorno, FR-010a, R8).</summary>
    EstornoCompra = 6,

    /// <summary>Entrada: devolução do débito de um estorno recusado ou expirado (spec 027, R8).</summary>
    DevolucaoEstorno = 7,

    /// <summary>Saída: pagamento de dívida da carteira; só Contas cria, nunca vem numa <see cref="Movimentacao"/> (spec 027, R9).</summary>
    QuitacaoDivida = 8,
}

/// <summary>Direção de um lançamento: entrada soma ao saldo, saída subtrai.</summary>
public enum DirecaoLancamento
{
    Entrada = 1,
    Saida = 2,
}
