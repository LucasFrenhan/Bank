using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.SharedKernel.Aplicacao;

namespace Bank.SharedKernel.Mensageria.Transporte;

/// <summary>
/// <see cref="ISaidaDeEventos"/> sobre a tabela <c>outbox_eventos</c> do núcleo antigo (specs/020-modulo-transferencias,
/// FR-011; research R4): o registro entra no <see cref="MensageriaDbContext"/> do escopo, que participa da transação
/// compartilhada, e só é gravado com a confirmação da unidade de trabalho. O contexto de trace é capturado aqui.
/// </summary>
internal sealed class SaidaDeEventosOutbox(MensageriaDbContext contexto) : ISaidaDeEventos
{
    public void Adicionar(EventoDeIntegracao evento) => contexto.EventosOutbox.Add(EventoOutbox.De(evento));
}
