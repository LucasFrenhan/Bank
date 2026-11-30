using Bank.SharedKernel.Web;

namespace Bank.Api.ErrorHandling;

/// <summary>
/// Tipos de <c>ProblemDetails</c> usados pelo host (constituição, Princípio III; research R6). A tradução de falhas é a
/// comum de <see cref="ResultadoHttp"/> (specs/018-modulo-identidade, research R10), com os títulos de cada módulo; o
/// cadastro, último endpoint de negócio do host, foi para o módulo Identidade (specs/024-remover-nucleo-antigo, R2).
/// </summary>
public static class ResultadoHttpExtensions
{
    public const string PrefixoTipo = ResultadoHttp.PrefixoTipo;
}
