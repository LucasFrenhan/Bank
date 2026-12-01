using Bank.SharedKernel.Aplicacao;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;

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

    /// <summary>Espera sugerida no <c>Retry-After</c> de um 503 (specs/025-bandeira-externa, R9).</summary>
    public const int SegundosNovaTentativa = 5;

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
        var problema = TypedResults.Problem(
            detail: erro.Mensagem,
            statusCode: Status(erro.Tipo),
            title: titulos.Obter(erro.Codigo) ?? erro.Codigo,
            type: Tipo(erro.Codigo),
            extensions: erro.Detalhes is null ? null : new Dictionary<string, object?>(erro.Detalhes, StringComparer.Ordinal));

        return erro.Tipo == TipoErro.Indisponivel ? new ProblemaComNovaTentativa(problema, SegundosNovaTentativa) : problema;
    }

    private static int Status(TipoErro tipo) => tipo switch
    {
        TipoErro.Validacao => StatusCodes.Status400BadRequest,
        TipoErro.Conflito => StatusCodes.Status409Conflict,
        TipoErro.NaoAutorizado => StatusCodes.Status401Unauthorized,
        TipoErro.NaoEncontrado => StatusCodes.Status404NotFound,
        TipoErro.RegraDeNegocio => StatusCodes.Status422UnprocessableEntity,
        TipoErro.Indisponivel => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError,
    };
}

/// <summary>
/// <c>ProblemDetails</c> de um 503 com o cabeçalho <c>Retry-After</c> (specs/025-bandeira-externa, R9): a falha é da
/// dependência, e o cliente pode repetir a mesma requisição depois da espera.
/// </summary>
public sealed class ProblemaComNovaTentativa(ProblemHttpResult problema, int segundos) : IResult, IStatusCodeHttpResult, IValueHttpResult<ProblemDetails>
{
    public const string Cabecalho = "Retry-After";

    public ProblemHttpResult Problema { get; } = problema;

    public int Segundos { get; } = segundos;

    public int? StatusCode => Problema.StatusCode;

    public ProblemDetails? Value => Problema.ProblemDetails;

    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        httpContext.Response.Headers[Cabecalho] = Segundos.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Problema.ExecuteAsync(httpContext);
    }
}
