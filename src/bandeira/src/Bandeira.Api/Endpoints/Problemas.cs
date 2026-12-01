using System.Diagnostics;
using Bandeira.Api.Domain.Comum;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Bandeira.Api.Endpoints;

/// <summary>
/// Erros em <c>application/problem+json</c> (RFC 9457; Princípio III) com <c>type</c>
/// <c>urn:bandeira:problema:&lt;codigo&gt;</c> e <c>traceId</c> (contracts/bandeira-api.md, "Erros").
/// </summary>
internal static class Problemas
{
    public const string PrefixoTipo = "urn:bandeira:problema:";

    public static IResult De(Erro erro)
    {
        ArgumentNullException.ThrowIfNull(erro);
        if (erro.Campos is { } campos)
        {
            return Results.ValidationProblem(
                campos.ToDictionary(c => c.Key, c => c.Value),
                erro.Detalhe,
                type: PrefixoTipo + erro.Codigo,
                title: erro.Titulo);
        }

        return Results.Problem(erro.Detalhe, statusCode: Status(erro.Tipo), title: erro.Titulo, type: PrefixoTipo + erro.Codigo);
    }

    public static IResult Campo(string campo, string mensagem) =>
        De(Erro.Validacao(new Dictionary<string, string[]> { [campo] = [mensagem] }));

    public static ProblemHttpResult NaoAutenticado() => TypedResults.Problem(
        "Informe uma chave de API válida no cabeçalho X-Api-Key.",
        statusCode: StatusCodes.Status401Unauthorized,
        title: "Não autenticado",
        type: PrefixoTipo + "nao-autenticado");

    /// <summary>Completa todo ProblemDetails (inclusive os do framework) com <c>traceId</c> e um <c>type</c> da bandeira.</summary>
    public static void Completar(ProblemDetailsContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var problema = contexto.ProblemDetails;
        problema.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? contexto.HttpContext.TraceIdentifier;
        if (problema.Type is null || !problema.Type.StartsWith(PrefixoTipo, StringComparison.Ordinal))
        {
            problema.Type = PrefixoTipo + (problema.Status switch
            {
                StatusCodes.Status400BadRequest => "validacao",
                StatusCodes.Status401Unauthorized => "nao-autenticado",
                StatusCodes.Status404NotFound => "nao-encontrado",
                StatusCodes.Status405MethodNotAllowed => "metodo-nao-permitido",
                _ => "erro-interno",
            });
        }
    }

    private static int Status(TipoErro tipo) => tipo switch
    {
        TipoErro.Validacao => StatusCodes.Status400BadRequest,
        TipoErro.NaoEncontrado => StatusCodes.Status404NotFound,
        TipoErro.Conflito => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status422UnprocessableEntity,
    };
}

/// <summary><c>Idempotency-Key</c> (UUID) obrigatório onde o contrato pede; ausente ou inválido → <c>400</c>.</summary>
internal static class CabecalhoIdempotencia
{
    public const string Nome = "Idempotency-Key";

    public static bool TentarLer(HttpRequest requisicao, out Guid chave, out IResult? problema)
    {
        ArgumentNullException.ThrowIfNull(requisicao);
        if (Guid.TryParse(requisicao.Headers[Nome].ToString(), out chave) && chave != Guid.Empty)
        {
            problema = null;
            return true;
        }

        problema = Problemas.Campo(Nome, "Informe um UUID no cabeçalho Idempotency-Key.");
        return false;
    }
}
