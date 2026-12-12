using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Notificacoes.Infrastructure.Persistencia;

/// <summary>
/// Caixa de notificações no banco (specs/028-notificacoes-clientes, research R9, R10): as leituras usam os índices
/// <c>ix_notificacoes_cliente_usuario_criado</c> e <c>ix_notificacoes_cliente_nao_lidas</c>; "marcar todas" é um
/// <c>UPDATE</c> só, por <c>ExecuteUpdateAsync</c>.
/// </summary>
internal sealed class CaixaNotificacoesConsultas(NotificacoesDbContext contexto) : ICaixaNotificacoes
{
    public async Task<PaginaNotificacoes> ListarAsync(
        UsuarioId usuario, bool somenteNaoLidas, DateTimeOffset corte, int deslocamento, int quantidade, CancellationToken cancellationToken)
    {
        var filtro = contexto.NotificacoesCliente.AsNoTracking()
            .Where(n => n.UsuarioId == usuario && n.CriadoEm >= corte);
        if (somenteNaoLidas)
        {
            filtro = filtro.Where(n => n.LidaEm == null);
        }

        var total = await filtro.CountAsync(cancellationToken);
        var itens = total <= deslocamento
            ? []
            : await filtro.OrderByDescending(n => n.CriadoEm).ThenByDescending(n => n.Id)
                .Skip(deslocamento).Take(quantidade).ToListAsync(cancellationToken);
        return new PaginaNotificacoes(itens, total);
    }

    public Task<int> ContarNaoLidasAsync(UsuarioId usuario, DateTimeOffset corte, CancellationToken cancellationToken) =>
        contexto.NotificacoesCliente.CountAsync(n => n.UsuarioId == usuario && n.LidaEm == null && n.CriadoEm >= corte, cancellationToken);

    public Task<NotificacaoCliente?> ObterDoUsuarioAsync(NotificacaoClienteId id, UsuarioId usuario, DateTimeOffset corte, CancellationToken cancellationToken) =>
        contexto.NotificacoesCliente.SingleOrDefaultAsync(n => n.Id == id && n.UsuarioId == usuario && n.CriadoEm >= corte, cancellationToken);

    public Task SalvarAsync(CancellationToken cancellationToken) => contexto.SaveChangesAsync(cancellationToken);

    public Task<int> MarcarTodasLidasAsync(UsuarioId usuario, DateTimeOffset agora, DateTimeOffset corte, CancellationToken cancellationToken) =>
        contexto.NotificacoesCliente
            .Where(n => n.UsuarioId == usuario && n.LidaEm == null && n.CriadoEm >= corte)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.LidaEm, agora), cancellationToken);
}
