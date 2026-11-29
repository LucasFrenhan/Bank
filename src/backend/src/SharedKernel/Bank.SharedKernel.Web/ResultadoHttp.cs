using Bank.SharedKernel.Aplicacao;
using Microsoft.AspNetCore.Http;

namespace Bank.SharedKernel.Web;

/// <summary>
/// Traduz falhas tipadas em <c>ProblemDetails</c> com <c>type</c> estável <c>urn:bank:problema:&lt;codigo&gt;</c>
/// (constituição, Princípio III; specs/003-usuarios-carteiras, research R6; specs/018-modulo-identidade, research R10).
/// Usada pelos endpoints dos hosts e dos módulos; os títulos vêm de quem é dono de cada código. O <c>detail</c> nunca
/// repete dados enviados.
/// </summary>
public static class ResultadoHttp
{
    public const string PrefixoTipo = "urn:bank:problema:";

    public const string TituloValidacao = "Dados inválidos";

    public static string Tipo(string codigo) => PrefixoTipo + codigo;

    /// <summary>Converte os erros de uma falha na resposta HTTP correspondente.</summary>
    public static IResult ParaProblema(this Resultado resultado, TitulosProblema titulos)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        ArgumentNullException.ThrowIfNull(titulos);

        if (resultado.Sucesso)
        {
            throw new InvalidOperationException("Somente falhas são convertidas em ProblemDetails.");
        }

        var erros = resultado.Erros;

        if (erros.Any(e => e.Tipo == TipoErro.Validacao))
        {
            var porCampo = erros
                .Where(e => e.Tipo == TipoErro.Validacao)
                .GroupBy(e => e.Campo ?? string.Empty, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Mensagem).ToArray(), StringComparer.Ordinal);

            return TypedResults.ValidationProblem(
                porCampo,
                detail: "Um ou mais campos são inválidos.",
                title: TituloValidacao,
                type: Tipo(Erro.CodigoValidacao));
        }

        var erro = erros[0];
        return TypedResults.Problem(
            detail: erro.Mensagem,
            statusCode: Status(erro.Tipo),
            title: titulos.Obter(erro.Codigo) ?? erro.Codigo,
            type: Tipo(erro.Codigo),
            extensions: erro.Detalhes is null ? null : new Dictionary<string, object?>(erro.Detalhes, StringComparer.Ordinal));
    }

    private static int Status(TipoErro tipo) => tipo switch
    {
        TipoErro.Validacao => StatusCodes.Status400BadRequest,
        TipoErro.Conflito => StatusCodes.Status409Conflict,
        TipoErro.NaoAutorizado => StatusCodes.Status401Unauthorized,
        TipoErro.NaoEncontrado => StatusCodes.Status404NotFound,
        TipoErro.RegraDeNegocio => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status500InternalServerError,
    };
}
