using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Domain;

/// <summary>
/// Cancelamento pelo lojista, de cobrança por link ou direcionada (evento <c>cobranca.cancelada</c> v1;
/// specs/030-cobrancas-recebidas). Gerado em <see cref="Cobranca.Cancelar"/>.
/// </summary>
internal sealed record CobrancaCancelada(
    EventoId EventoId,
    CobrancaId CobrancaId,
    UsuarioId LojistaUsuarioId,
    string LojistaNome,
    UsuarioId? DestinatarioUsuarioId,
    decimal Valor,
    DateTimeOffset OcorridoEm) : EncerramentoCobranca(EventoId, CobrancaId, LojistaUsuarioId, Valor, OcorridoEm);
