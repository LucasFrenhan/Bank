using System.Security.Claims;
using Bank.Modulos.Contas.Application.Carteiras;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Bank.Modulos.Contas.Endpoints;

/// <summary>
/// Consulta da própria carteira (US3; contracts/usuarios-carteiras-api.md; dados bancários desde a
/// specs/012-dados-bancarios-carteira, contracts/carteira-minha.md 1.1.0). O usuário vem do
/// token (transporte); o caso de uso busca sempre o saldo atual. Mapeado pelo módulo desde a specs/019-modulo-contas
/// (research R10), com a mesma rota, tag, nome e respostas.
/// </summary>
internal static class CarteirasEndpoints
{
    public const string Grupo = "/api/v1/carteiras";
    public const string RotaMinha = Grupo + "/minha";

    public static IEndpointRouteBuilder MapCarteiras(this IEndpointRouteBuilder app)
    {
        app.MapGroup(Grupo)
            .WithTags("Carteiras")
            .MapGet("/minha", ObterMinhaAsync)
            .RequireAuthorization(PoliticasIdentidade.UsuarioAutenticado)
            .WithName("ObterMinhaCarteira")
            .WithSummary("Retorna a carteira e o saldo atual do usuário autenticado.")
            .Produces<MinhaCarteiraResposta>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> ObterMinhaAsync(ClaimsPrincipal usuario, ObterMinhaCarteira casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(usuarioId, cancellationToken);
        if (!resultado.Sucesso)
        {
            return resultado.ParaProblema(ErrosContas.Titulos);
        }

        var carteira = resultado.Valor;
        return TypedResults.Ok(new MinhaCarteiraResposta(
            carteira.CarteiraId.Valor,
            carteira.UsuarioId.Valor,
            carteira.NomeTitular,
            carteira.TipoConta.ToString(),
            carteira.Saldo,
            carteira.Moeda,
            carteira.AtualizadoEm,
            new ContaBancariaResposta(
                new BancoResposta(carteira.ContaBancaria.CodigoBanco, carteira.ContaBancaria.NomeBanco),
                carteira.ContaBancaria.Agencia,
                carteira.ContaBancaria.Numero,
                carteira.ContaBancaria.Digito,
                carteira.ContaBancaria.Tipo.ToString()),
            carteira.DividaEmAberto));
    }

    public sealed record MinhaCarteiraResposta(
        Guid CarteiraId,
        Guid UsuarioId,
        string NomeTitular,
        string TipoConta,
        decimal Saldo,
        string Moeda,
        DateTimeOffset AtualizadoEm,
        ContaBancariaResposta ContaBancaria,
        decimal DividaEmAberto);

    /// <summary>Dados bancários da conta, todos como texto (specs/012-dados-bancarios-carteira, contrato 1.1.0).</summary>
    public sealed record ContaBancariaResposta(
        BancoResposta Banco,
        string Agencia,
        string Numero,
        string Digito,
        string Tipo);

    public sealed record BancoResposta(string Codigo, string Nome);
}
