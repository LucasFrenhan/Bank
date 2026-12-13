using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Domain;

/// <summary>
/// Fato da emissão de uma cobrança, por link ou direcionada (evento <c>cobranca.emitida</c> v1;
/// specs/028-notificacoes-clientes, data-model §2; research R8). Gerado em <see cref="Cobranca.Emitir"/>.
/// </summary>
internal sealed record CobrancaEmitida(
    EventoId EventoId,
    CobrancaId CobrancaId,
    UsuarioId LojistaUsuarioId,
    string LojistaNome,
    UsuarioId? DestinatarioUsuarioId,
    decimal Valor,
    DateTimeOffset OcorridoEm);
