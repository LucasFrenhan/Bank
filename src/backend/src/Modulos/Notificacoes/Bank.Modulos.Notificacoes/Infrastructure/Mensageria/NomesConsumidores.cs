namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Nomes dos consumidores de Notificações (<c>eventos_processados.nome_consumidor</c>), usados como chave dos
/// manipuladores keyed (specs/023-modulo-notificacoes, research R6) e nas assinaturas de
/// <see cref="AssinaturasNotificacoes"/> (specs/024-remover-nucleo-antigo, research R4).
/// </summary>
internal static class NomesConsumidores
{
    public const string Transferencias = "notificacoes-transferencias";

    public const string Cobrancas = "notificacoes-cobrancas";

    /// <summary>specs/028-notificacoes-clientes, research R3.</summary>
    public const string CobrancasEmitidas = "notificacoes-cobrancas-emitidas";

    /// <summary>specs/028-notificacoes-clientes, research R3.</summary>
    public const string FaturasLiberadas = "notificacoes-faturas-liberadas";

    /// <summary>specs/028-notificacoes-clientes, research R3.</summary>
    public const string LembretesVencimento = "notificacoes-lembretes-vencimento";

    /// <summary>specs/030-cobrancas-recebidas, R7.</summary>
    public const string CobrancasRecusadas = "notificacoes-cobrancas-recusadas";

    /// <summary>specs/030-cobrancas-recebidas, R7.</summary>
    public const string CobrancasExpiradas = "notificacoes-cobrancas-expiradas";

    /// <summary>specs/030-cobrancas-recebidas, R7.</summary>
    public const string CobrancasCanceladas = "notificacoes-cobrancas-canceladas";
}
