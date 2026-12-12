using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Notificacoes.Infrastructure.Persistencia;

/// <summary>
/// Notificações ao cliente gravadas pelos consumidores (specs/028-notificacoes-clientes, research R2). Participa da unidade
/// de trabalho já aberta pelo consumidor; não abre transação própria.
/// </summary>
internal sealed class NotificacoesClienteRepositorio(NotificacoesDbContext contexto) : INotificacoesCliente
{
    public Task<bool> ExisteAsync(EventoId eventoId, UsuarioId usuarioId, TipoNotificacaoCliente tipo, CancellationToken cancellationToken) =>
        contexto.NotificacoesCliente.AnyAsync(n => n.EventoId == eventoId && n.UsuarioId == usuarioId && n.Tipo == tipo, cancellationToken);

    public async Task AdicionarAsync(NotificacaoCliente notificacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacao);

        contexto.NotificacoesCliente.Add(notificacao);
        await contexto.SaveChangesAsync(cancellationToken);
    }
}
