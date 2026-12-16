using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Domain;

/// <summary>
/// Fim do prazo sem resposta (evento <c>cobranca.expirada</c> v1; specs/030-cobrancas-recebidas). Gerado em
/// <see cref="Cobranca.Expirar"/>.
/// </summary>
internal sealed record CobrancaExpirada(
    EventoId EventoId,
    CobrancaId CobrancaId,
    UsuarioId LojistaUsuarioId,
    UsuarioId DestinatarioUsuarioId,
    string DestinatarioNome,
    decimal Valor,
    DateOnly ValidaAte,
    DateTimeOffset OcorridoEm) : EncerramentoCobranca(EventoId, CobrancaId, LojistaUsuarioId, Valor, OcorridoEm);
