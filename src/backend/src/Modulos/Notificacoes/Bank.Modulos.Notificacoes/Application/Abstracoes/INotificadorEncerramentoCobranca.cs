using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Notificacoes.Application.Abstracoes;

/// <summary>
/// O que as notificações do encerramento de uma cobrança sem pagamento precisam (specs/030-cobrancas-recebidas,
/// contracts/eventos.md): tudo vem no evento, sem consultar Cobranças.
/// </summary>
/// <param name="DestinatarioUsuarioId">Nulo só no cancelamento de cobrança por link.</param>
/// <param name="ContraparteNome">Quem encerrou ou não respondeu: a destinatária, ou a loja no cancelamento.</param>
internal sealed record NotificacaoEncerramentoCobranca(
    EventoId EventoId,
    CobrancaId CobrancaId,
    UsuarioId LojistaUsuarioId,
    UsuarioId? DestinatarioUsuarioId,
    string ContraparteNome,
    decimal Valor);

/// <summary>Efeito do consumo de <c>cobranca.cancelada</c>.</summary>
internal interface INotificadorCobrancaCancelada
{
    Task NotificarAsync(NotificacaoEncerramentoCobranca notificacao, CancellationToken cancellationToken);
}

/// <summary>Efeito do consumo de <c>cobranca.expirada</c>.</summary>
internal interface INotificadorCobrancaExpirada
{
    Task NotificarAsync(NotificacaoEncerramentoCobranca notificacao, CancellationToken cancellationToken);
}

/// <summary>Efeito do consumo de <c>cobranca.recusada</c>.</summary>
internal interface INotificadorCobrancaRecusada
{
    Task NotificarAsync(NotificacaoEncerramentoCobranca notificacao, CancellationToken cancellationToken);
}
