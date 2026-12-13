namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Motivo da recusa, gravado também na cobrança (specs/014-cartao-credito-cobrancas, FR-016; specs/025-bandeira-externa,
/// R9). Os valores existentes mantêm número e nome.
/// </summary>
public enum MotivoRecusa
{
    CartaoNaoAutorizado = 1,

    /// <summary>Agora vem da inadimplência informada pela bandeira.</summary>
    FaturaVencida = 2,
    LimiteInsuficiente = 3,

    /// <summary>Cartão ainda não registrado na bandeira (recusa local).</summary>
    CartaoPendenteRegistro = 4,

    /// <summary>A bandeira não deu resposta válida (503).</summary>
    ServicoPagamentoIndisponivel = 5,

    /// <summary>A bandeira recusou por bloqueio do cartão.</summary>
    CartaoBloqueado = 6,

    /// <summary>A bandeira recusou com um código que o Bank não conhece.</summary>
    RecusadaPelaBandeira = 7,

    /// <summary>Aprovação da cobrança direcionada sem cartão do titular (recusa local; specs/028-notificacoes-clientes, R7).</summary>
    SemCartao = 8,

    /// <summary>Aprovação da cobrança direcionada com o cartão do titular vencido (recusa local; specs/028-notificacoes-clientes, R7).</summary>
    CartaoVencido = 9,
}

/// <summary>Resultado da decisão da bandeira sobre um pagamento com o cartão (specs/021-modulo-cartoes, research R5).</summary>
public enum ResultadoDecisao
{
    Aprovada = 1,
    Recusada = 2,
}
