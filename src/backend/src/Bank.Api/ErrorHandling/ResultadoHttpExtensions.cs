using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Web;

namespace Bank.Api.ErrorHandling;

/// <summary>
/// Tradução de falhas em <c>ProblemDetails</c> nos endpoints do host (constituição, Princípio III; research R6;
/// contracts/usuarios-carteiras-api.md). A lógica é a comum de <see cref="ResultadoHttp"/>
/// (specs/018-modulo-identidade, research R10); aqui ficam só os títulos que Identidade e Contas publicam nos contratos
/// e os de idempotência (specs/019-modulo-contas, research R11). Os de cartão, fatura, cobrança e recebível são dos
/// módulos Cartões e Cobranças (specs/021-modulo-cartoes, specs/022-modulo-cobrancas, research R9).
/// </summary>
public static class ResultadoHttpExtensions
{
    public const string PrefixoTipo = ResultadoHttp.PrefixoTipo;

    private static readonly TitulosProblema Titulos = ErrosIdempotencia.Titulos.Combinar(ErrosIdentidade.Titulos).Combinar(ErrosContas.Titulos);

    public static string Tipo(string codigo) => ResultadoHttp.Tipo(codigo);

    /// <summary>Converte os erros de uma falha na resposta HTTP correspondente.</summary>
    public static IResult ParaProblema(this Resultado resultado) => resultado.ParaProblema(Titulos);
}
