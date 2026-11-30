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
}
