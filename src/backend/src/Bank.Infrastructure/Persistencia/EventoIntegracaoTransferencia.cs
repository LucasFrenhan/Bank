using System.Text.Json;
using Bank.Domain.Transferencias;
using Bank.Infrastructure.Mensageria.Contratos;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Infrastructure.Persistencia;

/// <summary>
/// Conversão do evento de domínio <see cref="TransferenciaConcluida"/> para a mensagem <c>transferencia.concluida</c>
/// v1 e para o <see cref="EventoDeIntegracao"/> gravado pela saída de eventos (specs/020-modulo-transferencias, FR-010 a
/// FR-012; research R5). O payload é o mesmo de antes, byte a byte.
/// </summary>
internal static class EventoIntegracaoTransferencia
{
    public static TransferenciaConcluidaV1 Mensagem(TransferenciaConcluida evento)
    {
        ArgumentNullException.ThrowIfNull(evento);

        return new TransferenciaConcluidaV1(
            evento.EventoId.Valor,
            TransferenciaConcluidaV1.TipoEventoValor,
            TransferenciaConcluida.Versao,
            evento.TransferenciaId.Valor,
            evento.PagadorUsuarioId.Valor,
            evento.PagadorNome,
            evento.RecebedorUsuarioId.Valor,
            evento.RecebedorNome,
            evento.Valor,
            evento.Descricao,
            evento.OcorridoEm);
    }

    public static EventoDeIntegracao De(TransferenciaConcluida evento) =>
        new(evento.EventoId, TransferenciaConcluida.Tipo, TransferenciaConcluida.Versao,
            JsonSerializer.Serialize(Mensagem(evento), TransferenciaConcluidaV1.Json), evento.OcorridoEm);
}
