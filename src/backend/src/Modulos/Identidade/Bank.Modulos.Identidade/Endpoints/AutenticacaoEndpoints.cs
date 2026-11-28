using Bank.Modulos.Identidade.Application.Autenticacao;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bank.Modulos.Identidade.Endpoints;

/// <summary>
/// Login, renovação e saída (contracts/usuarios-carteiras-api.md; specs/016-sessao-refresh-token,
/// contracts/autenticacao-sessao-api.md). O cadastro fica no host, porque é orquestrado pelo núcleo antigo
/// (specs/018-modulo-identidade, research R9). Somente transporte: converte o corpo em comando, chama o caso de uso
/// e traduz o resultado (constituição, Princípio II).
/// </summary>
internal static class AutenticacaoEndpoints
{
    public const string Grupo = "/api/v1/autenticacao";

    public static IEndpointRouteBuilder MapAutenticacao(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(Grupo).WithTags("Autenticação");

        grupo.MapPost("/login", LoginAsync)
            .WithName("Login")
            .WithSummary("Valida as credenciais, inicia a sessão e emite o token de acesso (JWT).")
            .WithDescription("Grava a credencial de renovação no cookie `bank_renovacao` (HttpOnly, Secure, SameSite=Strict, Path=/api/v1/autenticacao). Um cookie de sessão anterior é revogado.")
            .Produces<LoginResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        grupo.MapPost("/renovar", RenovarAsync)
            .WithName("RenovarSessao")
            .WithSummary("Troca a credencial de renovação do cookie por uma nova e emite um novo token de acesso.")
            .WithDescription("Lê e regrava o cookie `bank_renovacao`. Qualquer recusa (cookie ausente, vencido, revogado, sessão inativa, limite absoluto ou reuso) responde 401 `nao-autenticado` e remove o cookie.")
            .Produces<LoginResposta>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        grupo.MapPost("/sair", SairAsync)
            .WithName("Sair")
            .WithSummary("Encerra a sessão do cookie no servidor e remove o cookie.")
            .WithDescription("Idempotente: responde 204 com ou sem cookie. O token de acesso já emitido vale até expirar.")
            .Produces(StatusCodes.Status204NoContent);

        return app;
    }

    private static async Task<IResult> LoginAsync(LoginRequisicao requisicao, Autenticar casoDeUso, HttpContext contexto, CancellationToken cancellationToken)
    {
        var resultado = await casoDeUso.ExecutarAsync(
            new AutenticarComando(requisicao.Email, requisicao.Senha, CookieRenovacao.Ler(contexto.Request)),
            cancellationToken);

        return resultado.Sucesso ? Emitir(contexto.Response, resultado.Valor) : resultado.ParaProblema(ErrosIdentidade.Titulos);
    }

    private static async Task<IResult> RenovarAsync(RenovarSessao casoDeUso, HttpContext contexto, CancellationToken cancellationToken)
    {
        var resultado = await casoDeUso.ExecutarAsync(CookieRenovacao.Ler(contexto.Request), cancellationToken);
        if (resultado.Sucesso)
        {
            return Emitir(contexto.Response, resultado.Valor);
        }

        CookieRenovacao.Remover(contexto.Response);
        return resultado.ParaProblema(ErrosIdentidade.Titulos);
    }

    private static async Task<IResult> SairAsync(EncerrarSessao casoDeUso, HttpContext contexto, CancellationToken cancellationToken)
    {
        await casoDeUso.ExecutarAsync(CookieRenovacao.Ler(contexto.Request), cancellationToken);
        CookieRenovacao.Remover(contexto.Response);
        return TypedResults.NoContent();
    }

    /// <summary>Cookie novo, <c>no-store</c> e o corpo 1.1.0 (o valor da credencial nunca vai no corpo).</summary>
    private static Ok<LoginResposta> Emitir(HttpResponse resposta, SessaoEmitida sessao)
    {
        CookieRenovacao.Escrever(resposta, sessao.Credencial, sessao.CredencialExpiraEmSegundos);
        resposta.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new LoginResposta(
            sessao.Token,
            sessao.TipoToken,
            sessao.ExpiraEmSegundos,
            sessao.SessaoExpiraPorInatividadeEmSegundos,
            sessao.SessaoExpiraEmSegundos));
    }

    internal sealed record LoginRequisicao(string? Email, string? Senha);

    /// <summary>Corpo do login e da renovação (contrato 1.1.0: prazos da sessão em segundos, aditivos).</summary>
    internal sealed record LoginResposta(
        string TokenAcesso,
        string TipoToken,
        int ExpiraEmSegundos,
        int SessaoExpiraPorInatividadeEmSegundos,
        int SessaoExpiraEmSegundos);
}
