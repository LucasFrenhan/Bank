using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Filas que Notificações consome (specs/024-remover-nucleo-antigo, research R4; contracts/assinatura-de-eventos.md).
/// Os nomes são os da topologia da spec 010; a mensageria deriva deles a DLQ e as filas de espera.
/// </summary>
internal static class AssinaturasNotificacoes
{
    public static readonly AssinaturaDeEventos Transferencias = new(
        NomesConsumidores.Transferencias, "notificacoes.transferencias.fila", "transferencia.concluida", ComFilasEspera: true);

    /// <summary>Consumidor e filas de espera desde a specs/014-cartao-credito-cobrancas (US7).</summary>
    public static readonly AssinaturaDeEventos Cobrancas = new(
        NomesConsumidores.Cobrancas, "notificacoes.cobrancas.fila", "cobranca.paga", ComFilasEspera: true);

    /// <summary>Fatura fechada para o titular (specs/028-notificacoes-clientes, contracts/eventos.md §5).</summary>
    public static readonly AssinaturaDeEventos FaturasLiberadas = new(
        NomesConsumidores.FaturasLiberadas, "notificacoes.faturas-liberadas.fila", "cartoes.fatura-liberada", ComFilasEspera: true);

    /// <summary>Fatura perto do vencimento para o titular (specs/028-notificacoes-clientes, contracts/eventos.md §5).</summary>
    public static readonly AssinaturaDeEventos LembretesVencimento = new(
        NomesConsumidores.LembretesVencimento, "notificacoes.lembretes-vencimento.fila", "cartoes.lembrete-vencimento-gerado", ComFilasEspera: true);

    /// <summary>Nova cobrança direcionada para a destinatária (specs/028-notificacoes-clientes, contracts/eventos.md §5).</summary>
    public static readonly AssinaturaDeEventos CobrancasEmitidas = new(
        NomesConsumidores.CobrancasEmitidas, "notificacoes.cobrancas-emitidas.fila", "cobranca.emitida", ComFilasEspera: true);

    /// <summary>Recusa pela destinatária, para o lojista (specs/030-cobrancas-recebidas, contracts/eventos.md §4).</summary>
    public static readonly AssinaturaDeEventos CobrancasRecusadas = new(
        NomesConsumidores.CobrancasRecusadas, "notificacoes.cobrancas-recusadas.fila", "cobranca.recusada", ComFilasEspera: true);

    /// <summary>Expiração sem resposta, para o lojista (specs/030-cobrancas-recebidas, contracts/eventos.md §4).</summary>
    public static readonly AssinaturaDeEventos CobrancasExpiradas = new(
        NomesConsumidores.CobrancasExpiradas, "notificacoes.cobrancas-expiradas.fila", "cobranca.expirada", ComFilasEspera: true);

    /// <summary>Cancelamento pela loja, para a destinatária (specs/030-cobrancas-recebidas, contracts/eventos.md §4).</summary>
    public static readonly AssinaturaDeEventos CobrancasCanceladas = new(
        NomesConsumidores.CobrancasCanceladas, "notificacoes.cobrancas-canceladas.fila", "cobranca.cancelada", ComFilasEspera: true);
}
