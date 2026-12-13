using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;

namespace Bank.Modulos.Notificacoes.Application.Abstracoes;

/// <summary>
/// Gravação das notificações ao cliente pelos consumidores (specs/028-notificacoes-clientes, research R2). Como
/// <see cref="INotificacoesAuditoria"/>, participa da transação aberta pelo consumidor, sem transação própria.
/// </summary>
internal interface INotificacoesCliente
{
    /// <summary>Se já existe a notificação do evento para o destinatário e o tipo (2ª camada de idempotência).</summary>
    Task<bool> ExisteAsync(EventoId eventoId, UsuarioId usuarioId, TipoNotificacaoCliente tipo, CancellationToken cancellationToken);

    Task AdicionarAsync(NotificacaoCliente notificacao, CancellationToken cancellationToken);
}
