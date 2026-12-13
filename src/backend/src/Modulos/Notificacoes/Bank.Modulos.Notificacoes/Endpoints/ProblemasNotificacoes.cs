using Bank.Modulos.Notificacoes.Application.Caixa;
using Bank.SharedKernel;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Http;

namespace Bank.Modulos.Notificacoes.Endpoints;

/// <summary>ProblemDetails das rotas de Notificações (constituição, Princípio III; specs/028-notificacoes-clientes).</summary>
internal static class ProblemasNotificacoes
{
    /// <summary>Converte os erros de uma falha na resposta HTTP correspondente.</summary>
    public static IResult ParaProblema(this Resultado resultado) => resultado.ParaProblema(ErrosNotificacoes.Titulos);
}
