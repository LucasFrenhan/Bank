using Bandeira.Api.Application.Autorizacoes;
using Bandeira.Api.Application.Avisos;
using Bandeira.Api.Application.Cartoes;
using Bandeira.Api.Domain;
using Bandeira.Api.Endpoints.Autenticacao;

namespace Bandeira.Api.Endpoints;

/// <summary>Rotas do contrato v1 (contracts/bandeira-api.md). A autenticação vem antes, pelo middleware.</summary>
internal static class RotasV1
{
    public static IEndpointRouteBuilder MapRotasV1(this IEndpointRouteBuilder app)
    {
        var v1 = app.MapGroup("/v1")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        var cartoes = v1.MapGroup("/cartoes").WithTags("Cartões");
        cartoes.MapPost("/", RegistrarAsync).WithName("RegistrarCartao")
            .Produces<CartaoBandeiraResposta>(StatusCodes.Status201Created)
            .Produces<CartaoBandeiraResposta>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        cartoes.MapGet("/{cartaoId:guid}", ConsultarAsync).WithName("ConsultarCartao")
            .Produces<CartaoBandeiraResposta>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        cartoes.MapPost("/{cartaoId:guid}/pagamentos-fatura", PagamentoFaturaAsync).WithName("PagamentoFatura").WithTags("Avisos")
            .Produces<PagamentoFaturaResposta>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        cartoes.MapPost("/{cartaoId:guid}/inadimplencias", InadimplenciaAsync).WithName("Inadimplencia").WithTags("Avisos")
            .Produces<InadimplenciaResposta>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        var autorizacoes = v1.MapGroup("/autorizacoes").WithTags("Autorizações");
        autorizacoes.MapPost("/", AutorizarAsync).WithName("AutorizarCompra")
            .Produces<AutorizacaoResposta>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        autorizacoes.MapPost("/{autorizacaoId:guid}/confirmacao", ConfirmarAsync).WithName("ConfirmarAutorizacao")
            .Produces<ConfirmacaoResposta>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    private static async Task<IResult> RegistrarAsync(
        HttpRequest requisicao, PedidoRegistro pedido, EmissorAtual emissor, RegistrarCartao casoDeUso, CancellationToken cancellationToken)
    {
        if (!CabecalhoIdempotencia.TentarLer(requisicao, out var chave, out var problema))
        {
            return problema!;
        }

        var resultado = await casoDeUso.ExecutarAsync(emissor.Codigo, chave, pedido, cancellationToken);
        if (resultado.Valor is not { } registrado)
        {
            return Problemas.De(resultado.Erro!);
        }

        var corpo = CartaoBandeiraResposta.De(registrado.Cartao);
        return registrado.Criado ? Results.Created($"/v1/cartoes/{corpo.CartaoId}", corpo) : Results.Ok(corpo);
    }

    private static async Task<IResult> ConsultarAsync(Guid cartaoId, EmissorAtual emissor, ConsultarCartao casoDeUso, CancellationToken cancellationToken)
    {
        var resultado = await casoDeUso.ExecutarAsync(emissor.Codigo, CartaoBandeiraId.De(cartaoId), cancellationToken);
        return resultado.Valor is { } cartao ? Results.Ok(CartaoBandeiraResposta.De(cartao)) : Problemas.De(resultado.Erro!);
    }

    private static async Task<IResult> AutorizarAsync(
        HttpRequest requisicao, PedidoAutorizacao pedido, EmissorAtual emissor, AutorizarCompra casoDeUso, CancellationToken cancellationToken)
    {
        if (!CabecalhoIdempotencia.TentarLer(requisicao, out var chave, out var problema))
        {
            return problema!;
        }

        var resultado = await casoDeUso.ExecutarAsync(emissor.Codigo, chave, pedido, cancellationToken);
        return resultado.Valor is { } decidida ? Results.Ok(AutorizacaoResposta.De(decidida)) : Problemas.De(resultado.Erro!);
    }

    private static async Task<IResult> ConfirmarAsync(Guid autorizacaoId, EmissorAtual emissor, ConfirmarAutorizacao casoDeUso, CancellationToken cancellationToken)
    {
        var resultado = await casoDeUso.ExecutarAsync(emissor.Codigo, AutorizacaoBandeiraId.De(autorizacaoId), cancellationToken);
        return resultado.Valor is { } confirmada ? Results.Ok(ConfirmacaoResposta.De(confirmada)) : Problemas.De(resultado.Erro!);
    }

    private static async Task<IResult> PagamentoFaturaAsync(
        Guid cartaoId, HttpRequest requisicao, PedidoPagamentoFatura pedido, EmissorAtual emissor, RegistrarPagamentoFatura casoDeUso,
        CancellationToken cancellationToken)
    {
        if (ChaveDaFatura(requisicao, pedido.FaturaId) is { } problema)
        {
            return problema;
        }

        var resultado = await casoDeUso.ExecutarAsync(emissor.Codigo, CartaoBandeiraId.De(cartaoId), pedido, cancellationToken);
        return resultado.Valor is { } registrado ? Results.Ok(PagamentoFaturaResposta.De(registrado)) : Problemas.De(resultado.Erro!);
    }

    private static async Task<IResult> InadimplenciaAsync(
        Guid cartaoId, HttpRequest requisicao, PedidoInadimplencia pedido, EmissorAtual emissor, RegistrarInadimplencia casoDeUso,
        CancellationToken cancellationToken)
    {
        if (ChaveDaFatura(requisicao, pedido.FaturaId) is { } problema)
        {
            return problema;
        }

        var resultado = await casoDeUso.ExecutarAsync(emissor.Codigo, CartaoBandeiraId.De(cartaoId), pedido.FaturaId, cancellationToken);
        return resultado.Valor is { } registrada ? Results.Ok(InadimplenciaResposta.De(registrada)) : Problemas.De(resultado.Erro!);
    }

    /// <summary>Nos avisos, <c>Idempotency-Key</c> = <c>faturaId</c> (contracts/bandeira-api.md).</summary>
    private static IResult? ChaveDaFatura(HttpRequest requisicao, Guid? faturaId)
    {
        if (!CabecalhoIdempotencia.TentarLer(requisicao, out var chave, out var problema))
        {
            return problema;
        }

        return faturaId is { } fatura && fatura != chave
            ? Problemas.Campo(CabecalhoIdempotencia.Nome, "A Idempotency-Key precisa ser o faturaId.")
            : null;
    }
}
