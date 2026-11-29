using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Http;

namespace Bank.Modulos.Cartoes.Endpoints;

/// <summary>
/// ProblemDetails das rotas de Cartões (constituição, Princípio III; specs/021-modulo-cartoes, research R14): os
/// títulos do módulo combinados com os de recusa do contrato, de idempotência, de Identidade e de Contas.
/// </summary>
internal static class ProblemasCartoes
{
    private static readonly TitulosProblema Titulos = ErrosCartao.Titulos
        .Combinar(ErrosFatura.Titulos)
        .Combinar(ErrosCartoes.Titulos)
        .Combinar(ErrosIdempotencia.Titulos)
        .Combinar(ErrosIdentidade.Titulos)
        .Combinar(ErrosContas.Titulos);

    /// <summary>Converte os erros de uma falha na resposta HTTP correspondente.</summary>
    public static IResult ParaProblema(this Resultado resultado) => resultado.ParaProblema(Titulos);
}
