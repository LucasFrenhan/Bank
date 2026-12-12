using Bandeira.Api.Application.Estornos;
using Bandeira.Api.Domain;

namespace Bandeira.Api.Endpoints;

/// <summary>
/// Rotas do operador da bandeira (specs/027-pagamento-parcial-estorno, contracts/bandeira-api.md, "Operador"): decide os
/// estornos pendentes e inicia estornos. A autenticação do operador vem antes, pelo middleware.
/// </summary>
internal static class RotasOperacao
{
    public static IEndpointRouteBuilder MapRotasOperacao(this IEndpointRouteBuilder app)
    {
        var operacao = app.MapGroup("/operacao/v1").WithTags("Operação")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        var estornos = operacao.MapGroup("/estornos");
        estornos.MapGet("/", ListarAsync).WithName("ListarEstornos")
            .Produces<EstornosOperacaoResposta>()
            .ProducesValidationProblem();
        estornos.MapPost("/{estornoId:guid}/aprovacao", AprovarAsync).WithName("AprovarEstorno")
            .Produces<EstornoOperacaoResposta>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        estornos.MapPost("/{estornoId:guid}/recusa", RecusarAsync).WithName("RecusarEstorno")
            .Produces<EstornoOperacaoResposta>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        operacao.MapPost("/autorizacoes/{autorizacaoId:guid}/estornos", IniciarAsync).WithName("IniciarEstorno")
            .Produces<EstornoOperacaoResposta>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    private static async Task<IResult> ListarAsync(string? situacao, ListarEstornos casoDeUso, CancellationToken cancellationToken)
    {
        var filtro = CodigosEstorno.SituacaoDe(situacao);
        if (situacao is not null && filtro is null)
        {
            return Problemas.Campo("situacao", "Use pendente, aprovado ou recusado.");
        }

        var lista = await casoDeUso.ExecutarAsync(filtro, cancellationToken);
        return Results.Ok(new EstornosOperacaoResposta([.. lista.Select(EstornoOperacaoResposta.De)]));
    }

    private static async Task<IResult> AprovarAsync(Guid estornoId, DecidirEstorno casoDeUso, CancellationToken cancellationToken)
    {
        var resultado = await casoDeUso.AprovarAsync(EstornoBandeiraId.De(estornoId), cancellationToken);
        return resultado.Valor is { } estorno ? Results.Ok(EstornoOperacaoResposta.De(estorno)) : Problemas.De(resultado.Erro!);
    }

    private static async Task<IResult> RecusarAsync(Guid estornoId, PedidoRecusaEstorno pedido, DecidirEstorno casoDeUso, CancellationToken cancellationToken)
    {
        var resultado = await casoDeUso.RecusarAsync(EstornoBandeiraId.De(estornoId), pedido, cancellationToken);
        return resultado.Valor is { } estorno ? Results.Ok(EstornoOperacaoResposta.De(estorno)) : Problemas.De(resultado.Erro!);
    }

    private static async Task<IResult> IniciarAsync(Guid autorizacaoId, IniciarEstornoOperador casoDeUso, CancellationToken cancellationToken)
    {
        var resultado = await casoDeUso.ExecutarAsync(AutorizacaoBandeiraId.De(autorizacaoId), cancellationToken);
        return resultado.Valor is { } estorno ? Results.Ok(EstornoOperacaoResposta.De(estorno)) : Problemas.De(resultado.Erro!);
    }
}
