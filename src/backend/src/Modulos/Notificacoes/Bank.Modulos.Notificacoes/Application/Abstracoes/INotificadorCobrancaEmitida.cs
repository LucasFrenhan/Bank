using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Notificacoes.Application.Abstracoes;

/// <summary>
/// O que a notificação de nova cobrança precisa (specs/028-notificacoes-clientes, FR-027; contracts/eventos.md §1): tudo
/// vem no evento, sem consultar Cobranças. Sem destinatário, a cobrança é por link e ninguém é notificado.
/// </summary>
internal sealed record NotificacaoCobrancaEmitida(
    EventoId EventoId,
    CobrancaId CobrancaId,
    UsuarioId LojistaUsuarioId,
    string LojistaNome,
    UsuarioId? DestinatarioUsuarioId,
    decimal Valor);

/// <summary>Efeito do consumo de <c>cobranca.emitida</c>.</summary>
internal interface INotificadorCobrancaEmitida
{
    Task NotificarAsync(NotificacaoCobrancaEmitida notificacao, CancellationToken cancellationToken);
}
