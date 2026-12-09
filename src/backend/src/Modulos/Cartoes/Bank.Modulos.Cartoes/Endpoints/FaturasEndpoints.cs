using System.Security.Claims;
using Bank.Modulos.Cartoes.Application.Faturas;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bank.Modulos.Cartoes.Endpoints;

/// <summary>Faturas do cartão da PF (specs/014-cartao-credito-cobrancas, US4 e US5; contracts/cartoes-cobrancas-api.md). Só transporte.</summary>
internal static class FaturasEndpoints
{
    public const string Grupo = "/api/v1/faturas";

    public static IEndpointRouteBuilder MapFaturasEndpoints(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(Grupo).WithTags("Faturas")
            .RequireAuthorization(PoliticasIdentidade.UsuarioAutenticado, PoliticasIdentidade.Permissao(Permissao.UsarCartaoCredito));

        grupo.MapGet("/", ListarAsync)
            .WithName("ListarFaturas")
            .WithSummary("Faturas do cartão, da mais nova para a mais antiga, com a do ciclo atual.")
            .Produces<PaginaFaturasResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        grupo.MapGet("/{competencia}", ObterAsync)
            .WithName("ObterFatura")
            .WithSummary("Fatura do mês (AAAA-MM), com os lançamentos.")
            .WithDescription("valorAPagar traz o total com os juros de hoje em faturas disponíveis ou vencidas. sequencia é opcional (padrão 1); nos lançamentos parcelados, parcela e restante mostram a parcela N de X e o quanto falta.")
            .Produces<FaturaDetalhadaResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        grupo.MapPost("/{competencia}/pagar", PagarAsync)
            .WithName("PagarFatura")
            .WithSummary("Paga o total da fatura com o saldo da carteira, com idempotência.")
            .WithDescription("Fatura vencida inclui juros por dia de atraso. O limite usado pelas compras volta a ficar disponível. Antes do fechamento, paga o total lançado até o momento, sem juros (adiantamento), se não houver fatura vencida no cartão. sequencia é opcional (padrão 1).")
            .ComChaveIdempotencia("UUID gerado pelo cliente; reenvios com a mesma chave não debitam de novo.")
            .Produces<FaturaDetalhadaResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    private static async Task<IResult> ListarAsync(
        [FromQuery] string? pagina, [FromQuery] string? tamanhoPagina, ClaimsPrincipal usuario, ListarFaturas casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new ListarFaturasConsulta(usuarioId, pagina, tamanhoPagina), cancellationToken);
        return resultado.Sucesso
            ? TypedResults.Ok(new PaginaFaturasResposta(
                [.. resultado.Valor.Itens.Select(FaturaResposta.De)], resultado.Valor.PaginaAtual, resultado.Valor.TamanhoPagina, resultado.Valor.TotalItens))
            : resultado.ParaProblema();
    }

    private static async Task<IResult> ObterAsync(
        string competencia, [FromQuery] string? sequencia, ClaimsPrincipal usuario, ObterFatura casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new ObterFaturaConsulta(usuarioId, competencia, sequencia), cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(FaturaDetalhadaResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    private static async Task<IResult> PagarAsync(
        string competencia,
        [FromQuery] string? sequencia,
        [FromHeader(Name = EndpointsIdempotentes.CabecalhoIdempotencia)] string? chaveIdempotencia,
        ClaimsPrincipal usuario,
        PagarFatura casoDeUso,
        CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new PagarFaturaComando(usuarioId, competencia, chaveIdempotencia, sequencia), cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(FaturaDetalhadaResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    /// <summary>Período em minúsculas, como no contrato (specs/026-parcelamento-compras).</summary>
    private static string Texto(PeriodoFatura periodo) => periodo switch
    {
        PeriodoFatura.Passada => "passada",
        PeriodoFatura.Atual => "atual",
        _ => "futura",
    };

    /// <summary>Se a fatura pode ser adiantada e, se não, o motivo (specs/026-parcelamento-compras, FR-016a).</summary>
    public sealed record AdiantamentoResposta(bool Disponivel, string? Motivo);

    /// <summary>Fatura sem lançamentos, para a lista.</summary>
    public sealed record FaturaResposta(
        string Competencia,
        DateOnly Inicio,
        DateOnly Fechamento,
        DateOnly Vencimento,
        string Situacao,
        decimal Total,
        int DiasAtraso,
        decimal Juros,
        decimal? ValorAPagar,
        DateTimeOffset? PagaEm,
        decimal? ValorPago,
        int Sequencia,
        string Periodo,
        bool Adiantada,
        AdiantamentoResposta Adiantamento)
    {
        public static FaturaResposta De(DetalheFatura f)
        {
            ArgumentNullException.ThrowIfNull(f);
            return new FaturaResposta(
                f.Competencia.ToString(), f.Inicio, f.Fechamento, f.Vencimento, f.Situacao.ToString(), f.Total, f.DiasAtraso, f.Juros, f.ValorAPagar, f.PagaEm, f.ValorPago,
                f.Sequencia, Texto(f.Periodo), f.Adiantada, new AdiantamentoResposta(f.Adiantamento.Disponivel, f.Adiantamento.Motivo));
        }
    }

    public sealed record PaginaFaturasResposta(IReadOnlyList<FaturaResposta> Itens, int PaginaAtual, int TamanhoPagina, int TotalItens);

    public sealed record ParcelaResposta(int Numero, int Quantidade);

    public sealed record RestanteResposta(decimal Valor, int Parcelas, int ParcelasAdiantadas);

    /// <param name="Parcela">Nula na compra à vista (specs/026-parcelamento-compras, FR-013).</param>
    /// <param name="Restante">Nulo na compra à vista.</param>
    public sealed record LancamentoFaturaResposta(
        string Estabelecimento, string Descricao, decimal Valor, DateOnly DataCompra, ParcelaResposta? Parcela, RestanteResposta? Restante);

    public sealed record FaturaDetalhadaResposta(
        string Competencia,
        DateOnly Inicio,
        DateOnly Fechamento,
        DateOnly Vencimento,
        string Situacao,
        decimal Total,
        int DiasAtraso,
        decimal Juros,
        decimal? ValorAPagar,
        DateTimeOffset? PagaEm,
        decimal? ValorPago,
        IReadOnlyList<LancamentoFaturaResposta> Lancamentos,
        int Sequencia,
        string Periodo,
        bool Adiantada,
        AdiantamentoResposta Adiantamento)
    {
        public static FaturaDetalhadaResposta De(DetalheFatura f)
        {
            ArgumentNullException.ThrowIfNull(f);
            return new FaturaDetalhadaResposta(
                f.Competencia.ToString(), f.Inicio, f.Fechamento, f.Vencimento, f.Situacao.ToString(), f.Total, f.DiasAtraso, f.Juros, f.ValorAPagar, f.PagaEm, f.ValorPago,
                [.. f.Lancamentos.Select(l => new LancamentoFaturaResposta(
                    l.Estabelecimento,
                    l.Descricao,
                    l.Valor,
                    l.DataCompra,
                    l.Parcela is null ? null : new ParcelaResposta(l.Parcela.Numero, l.Parcela.Quantidade),
                    l.Restante is null ? null : new RestanteResposta(l.Restante.Valor, l.Restante.Parcelas, l.Restante.ParcelasAdiantadas)))],
                f.Sequencia,
                Texto(f.Periodo),
                f.Adiantada,
                new AdiantamentoResposta(f.Adiantamento.Disponivel, f.Adiantamento.Motivo));
        }
    }
}
