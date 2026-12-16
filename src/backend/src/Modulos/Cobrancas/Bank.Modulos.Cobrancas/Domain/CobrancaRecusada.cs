using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Domain;

/// <summary>Recusa pela destinatária (evento <c>cobranca.recusada</c> v1; specs/030-cobrancas-recebidas). Gerado em <see cref="Cobranca.Recusar"/>.</summary>
internal sealed record CobrancaRecusada(
    EventoId EventoId,
    CobrancaId CobrancaId,
    UsuarioId LojistaUsuarioId,
    UsuarioId DestinatarioUsuarioId,
    string DestinatarioNome,
    decimal Valor,
    DateTimeOffset OcorridoEm) : EncerramentoCobranca(EventoId, CobrancaId, LojistaUsuarioId, Valor, OcorridoEm);
