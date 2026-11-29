namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>Motivo da recusa da bandeira, gravado também na cobrança (specs/014-cartao-credito-cobrancas, FR-016).</summary>
public enum MotivoRecusa
{
    CartaoNaoAutorizado = 1,
    FaturaVencida = 2,
    LimiteInsuficiente = 3,
}

/// <summary>Resultado da decisão da bandeira sobre um pagamento com o cartão (specs/021-modulo-cartoes, research R5).</summary>
public enum ResultadoDecisao
{
    Aprovada = 1,
    Recusada = 2,
}
