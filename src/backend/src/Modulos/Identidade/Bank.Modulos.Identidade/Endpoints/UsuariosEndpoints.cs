using System.Security.Claims;
using Bank.Modulos.Identidade.Application.Usuarios;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Bank.Modulos.Identidade.Endpoints;

/// <summary>
/// Dados do titular autenticado (specs/005-usuarios-me; contracts/usuarios-me-api.md). O titular
/// vem só do token; a resposta não pode ser guardada em cache (dados pessoais).
/// </summary>
internal static class UsuariosEndpoints
{
    public const string Grupo = "/api/v1/usuarios";

    public static IEndpointRouteBuilder MapUsuarios(this IEndpointRouteBuilder app)
    {
        app.MapGroup(Grupo)
            .WithTags("Usuários")
            .MapGet("/me", ObterAsync)
            .RequireAuthorization(PoliticasIdentidade.UsuarioAutenticado)
            .WithName("ObterTitular")
            .WithSummary("Retorna os dados cadastrais do usuário autenticado.")
            .Produces<TitularResposta>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> ObterAsync(
        ClaimsPrincipal usuario,
        ObterTitular casoDeUso,
        HttpResponse resposta,
        CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(usuarioId, cancellationToken);
        if (!resultado.Sucesso)
        {
            return resultado.ParaProblema(ErrosIdentidade.Titulos);
        }

        var titular = resultado.Valor;
        resposta.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new TitularResposta(
            titular.UsuarioId.Valor,
            titular.NomeCompleto,
            titular.Email,
            titular.Documento,
            titular.TipoConta.ToString(),
            titular.CriadoEm));
    }

    internal sealed record TitularResposta(
        Guid UsuarioId,
        string NomeCompleto,
        string Email,
        string Documento,
        string TipoConta,
        DateTimeOffset CriadoEm);
}
