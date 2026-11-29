using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Http;

namespace Bank.Modulos.Cobrancas.Endpoints;

/// <summary>
/// ProblemDetails das rotas de Cobranças e Recebíveis (constituição, Princípio III; specs/022-modulo-cobrancas, research
/// R9): os títulos do módulo combinados com os de recusa do contrato de Cartões, de idempotência, de Identidade e de
/// Contas.
/// </summary>
internal static class ProblemasCobrancas
{
    private static readonly TitulosProblema Titulos = ErrosCobranca.Titulos
        .Combinar(ErrosRecebivel.Titulos)
        .Combinar(ErrosCartoes.Titulos)
        .Combinar(ErrosIdempotencia.Titulos)
        .Combinar(ErrosIdentidade.Titulos)
        .Combinar(ErrosContas.Titulos);

    /// <summary>Converte os erros de uma falha na resposta HTTP correspondente.</summary>
    public static IResult ParaProblema(this Resultado resultado) => resultado.ParaProblema(Titulos);
}
