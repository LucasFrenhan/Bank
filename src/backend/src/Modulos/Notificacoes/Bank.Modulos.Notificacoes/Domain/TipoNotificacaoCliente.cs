namespace Bank.Modulos.Notificacoes.Domain;

/// <summary>
/// Tipo de uma notificação ao cliente (specs/028-notificacoes-clientes, data-model §1). Gravado e exposto na API com o
/// nome do valor (<c>TransferenciaRecebida</c>...). Novos valores podem surgir.
/// </summary>
internal enum TipoNotificacaoCliente
{
    /// <summary>Recebedor de uma transferência concluída.</summary>
    TransferenciaRecebida = 1,

    /// <summary>Lojista de uma cobrança paga.</summary>
    PagamentoCobrancaAprovado = 2,

    /// <summary>PF destinatária de uma cobrança direcionada.</summary>
    NovaCobranca = 3,

    /// <summary>Titular de uma fatura liberada com valor.</summary>
    FaturaFechada = 4,

    /// <summary>Titular de uma fatura perto do vencimento.</summary>
    FaturaAVencer = 5,

    /// <summary>Lojista de uma cobrança recusada pela destinatária (specs/030-cobrancas-recebidas).</summary>
    CobrancaRecusada = 6,

    /// <summary>Lojista de uma cobrança que expirou sem resposta (specs/030-cobrancas-recebidas).</summary>
    CobrancaExpirada = 7,

    /// <summary>PF destinatária de uma cobrança cancelada pela loja (specs/030-cobrancas-recebidas).</summary>
    CobrancaCancelada = 8,
}
