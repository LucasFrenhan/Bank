using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Domain;

namespace Bank.Modulos.Notificacoes.Application.Abstracoes;

/// <summary>Uma página de notificações e o total do filtro.</summary>
internal sealed record PaginaNotificacoes(IReadOnlyList<NotificacaoCliente> Itens, int TotalItens);

/// <summary>
/// Leitura e marcação da caixa de notificações do usuário (specs/028-notificacoes-clientes, FR-016–FR-022; research R9).
/// Toda operação filtra pelo usuário e por <c>criado_em &gt;= corte</c> (retenção).
/// </summary>
internal interface ICaixaNotificacoes
{
    /// <summary>Lista em ordem decrescente de criação e de id, sem rastreamento.</summary>
    Task<PaginaNotificacoes> ListarAsync(
        UsuarioId usuario, bool somenteNaoLidas, DateTimeOffset corte, int deslocamento, int quantidade, CancellationToken cancellationToken);

    Task<int> ContarNaoLidasAsync(UsuarioId usuario, DateTimeOffset corte, CancellationToken cancellationToken);

    /// <summary>A notificação do usuário, rastreada para marcar; nula se inexistente, de outro usuário ou fora da retenção.</summary>
    Task<NotificacaoCliente?> ObterDoUsuarioAsync(NotificacaoClienteId id, UsuarioId usuario, DateTimeOffset corte, CancellationToken cancellationToken);

    Task SalvarAsync(CancellationToken cancellationToken);

    /// <summary>Marca todas as não lidas do usuário dentro da retenção, sem carregar entidades; devolve quantas mudaram.</summary>
    Task<int> MarcarTodasLidasAsync(UsuarioId usuario, DateTimeOffset agora, DateTimeOffset corte, CancellationToken cancellationToken);
}
