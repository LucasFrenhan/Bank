using Bank.Api.ErrorHandling;
using Bank.Application.Usuarios;
using Bank.Modulos.Contas.Contratos;

namespace Bank.Api.Endpoints;

/// <summary>
/// Cadastro (contracts/usuarios-carteiras-api.md). Fica no host porque o caso de uso é orquestrado pelo núcleo antigo,
/// entre Identidade e Contas (specs/018-modulo-identidade, research R9); login, renovação e saída são endpoints do
/// módulo Identidade, no mesmo grupo. Somente transporte: converte o corpo em comando, chama o caso de uso e traduz o
/// resultado (constituição, Princípio II).
/// </summary>
public static class AutenticacaoEndpoints
{
    public const string Grupo = "/api/v1/autenticacao";

    /// <summary>Location do cadastro: a carteira do titular, rota mapeada pelo módulo Contas (specs/019-modulo-contas, R10).</summary>
    public const string RotaCarteiraDoTitular = "/api/v1/carteiras/minha";

    public static IEndpointRouteBuilder MapAutenticacaoEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGroup(Grupo).WithTags("Autenticação")
            .MapPost("/registrar", RegistrarAsync)
            .WithName("Registrar")
            .WithSummary("Cadastra um usuário PF ou PJ e cria sua carteira.")
            .Produces<UsuarioRegistradoResposta>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> RegistrarAsync(RegistrarRequisicao requisicao, RegistrarUsuario casoDeUso, CancellationToken cancellationToken)
    {
        var resultado = await casoDeUso.ExecutarAsync(
            new RegistrarUsuarioComando(requisicao.NomeCompleto, requisicao.Email, requisicao.Documento, requisicao.TipoConta, requisicao.Senha),
            cancellationToken);

        if (!resultado.Sucesso)
        {
            return resultado.ParaProblema();
        }

        var usuario = resultado.Valor;
        return TypedResults.Created(
            RotaCarteiraDoTitular,
            new UsuarioRegistradoResposta(
                usuario.UsuarioId.Valor,
                usuario.CarteiraId.Valor,
                usuario.NomeCompleto,
                usuario.Email,
                usuario.Documento,
                usuario.TipoConta.ToString(),
                usuario.SaldoInicial,
                usuario.Moeda));
    }

    /// <summary>Campos opcionais: ausências e valores inválidos viram erros por campo (research R6).</summary>
    public sealed record RegistrarRequisicao(string? NomeCompleto, string? Email, string? Documento, string? TipoConta, string? Senha);

    public sealed record UsuarioRegistradoResposta(
        Guid UsuarioId,
        Guid CarteiraId,
        string NomeCompleto,
        string Email,
        string Documento,
        string TipoConta,
        decimal SaldoInicial,
        string Moeda);
}
