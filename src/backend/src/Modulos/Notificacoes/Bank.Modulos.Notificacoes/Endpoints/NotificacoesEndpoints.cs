using System.Security.Claims;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Caixa;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bank.Modulos.Notificacoes.Endpoints;

/// <summary>
/// Caixa de notificações do usuário autenticado (specs/028-notificacoes-clientes, US1; contracts/bank-api.md §1). Só
/// transporte: cada rota vê apenas as notificações do usuário do token, dentro da retenção.
/// </summary>
internal static class NotificacoesEndpoints
{
    public const string Grupo = "/api/v1/notificacoes";

    public static IEndpointRouteBuilder MapNotificacoesEndpoints(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(Grupo).WithTags("Notificações").RequireAuthorization(PoliticasIdentidade.UsuarioAutenticado);

        grupo.MapGet("/", ListarAsync)
            .WithName("ListarNotificacoes")
            .WithSummary("Notificações do usuário, das mais novas para as mais antigas, dos últimos 90 dias.")
            .WithDescription("tipo e recurso.tipo podem ganhar valores novos; o cliente deve tolerar valores desconhecidos.")
            .Produces<PaginaNotificacoesResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        // Rota literal: tem precedência sobre /{notificacaoId}.
        grupo.MapGet("/nao-lidas/contagem", ContarNaoLidasAsync)
            .WithName("ContarNotificacoesNaoLidas")
            .WithSummary("Quantidade de notificações não lidas, para o sino.")
            .Produces<ContagemNaoLidasResposta>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        grupo.MapPost("/lidas", MarcarTodasAsync)
            .WithName("MarcarTodasNotificacoesLidas")
            .WithSummary("Marca como lidas todas as notificações não lidas do usuário.")
            .Produces<MarcadasResposta>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        grupo.MapPost("/{notificacaoId}/lida", MarcarLidaAsync)
            .WithName("MarcarNotificacaoLida")
            .WithSummary("Marca uma notificação do usuário como lida; repetir devolve a mesma data.")
            .WithDescription("404 notificacao-nao-encontrada para id inexistente, de outro usuário ou fora da retenção.")
            .Produces<NotificacaoResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> ListarAsync(
        [FromQuery] string? pagina,
        [FromQuery] string? tamanhoPagina,
        [FromQuery] string? somenteNaoLidas,
        ClaimsPrincipal usuario,
        ListarNotificacoes casoDeUso,
        CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new ListarNotificacoesConsulta(usuarioId, pagina, tamanhoPagina, somenteNaoLidas), cancellationToken);
        return resultado.Sucesso
            ? TypedResults.Ok(new PaginaNotificacoesResposta(
                [.. resultado.Valor.Itens.Select(NotificacaoResposta.De)], resultado.Valor.PaginaAtual, resultado.Valor.TamanhoPagina, resultado.Valor.TotalItens))
            : resultado.ParaProblema();
    }

    private static async Task<IResult> ContarNaoLidasAsync(ClaimsPrincipal usuario, ContarNaoLidas casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(new ContagemNaoLidasResposta(await casoDeUso.ExecutarAsync(usuarioId, cancellationToken)));
    }

    private static async Task<IResult> MarcarLidaAsync(string notificacaoId, ClaimsPrincipal usuario, MarcarLida casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new MarcarLidaComando(usuarioId, notificacaoId), cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(NotificacaoResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    private static async Task<IResult> MarcarTodasAsync(ClaimsPrincipal usuario, MarcarTodasLidas casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(new MarcadasResposta(await casoDeUso.ExecutarAsync(usuarioId, cancellationToken)));
    }

    /// <param name="Competencia">Só na fatura localizada em Cartões: <c>AAAA-MM</c> (specs/029-notificacoes-frontend, R2).</param>
    /// <param name="Sequencia">Só na fatura localizada: ≥ 1.</param>
    public sealed record RecursoResposta(string Tipo, Guid Id, string? Competencia, int? Sequencia);

    public sealed record NotificacaoResposta(
        Guid NotificacaoId,
        string Tipo,
        string Titulo,
        string Mensagem,
        RecursoResposta Recurso,
        DateTimeOffset CriadoEm,
        DateTimeOffset? LidaEm)
    {
        public static NotificacaoResposta De(NotificacaoLocalizada localizada)
        {
            ArgumentNullException.ThrowIfNull(localizada);

            var notificacao = localizada.Notificacao;
            return new NotificacaoResposta(
                notificacao.Id.Valor,
                notificacao.Tipo.ToString(),
                notificacao.Titulo,
                notificacao.Mensagem,
                new RecursoResposta(notificacao.RecursoTipo, notificacao.RecursoId.Valor, localizada.Fatura?.Competencia, localizada.Fatura?.Sequencia),
                notificacao.CriadoEm,
                notificacao.LidaEm);
        }
    }

    public sealed record PaginaNotificacoesResposta(IReadOnlyList<NotificacaoResposta> Itens, int PaginaAtual, int TamanhoPagina, int TotalItens);

    public sealed record ContagemNaoLidasResposta(int NaoLidas);

    public sealed record MarcadasResposta(int Marcadas);
}
