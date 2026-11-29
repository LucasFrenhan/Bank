namespace Bank.SharedKernel.Aplicacao;

/// <summary>
/// Evento de integração já serializado pelo contexto dono do formato (specs/020-modulo-transferencias, FR-011 e FR-012;
/// research R4 e R5): identificador, tipo e versão da mensagem, payload JSON e instante do fato.
/// </summary>
public sealed record EventoDeIntegracao(EventoId Id, string Tipo, int Versao, string Payload, DateTimeOffset OcorridoEm);

/// <summary>
/// Saída de eventos de integração pelo outbox (constituição, Princípio IV; specs/020-modulo-transferencias, research
/// R4). Abstração técnica comum, sem regra de contexto: registra o evento para gravação na unidade de trabalho em
/// andamento. Não grava nem publica sozinha; o evento só existe se a unidade for confirmada.
/// </summary>
public interface ISaidaDeEventos
{
    void Adicionar(EventoDeIntegracao evento);
}
