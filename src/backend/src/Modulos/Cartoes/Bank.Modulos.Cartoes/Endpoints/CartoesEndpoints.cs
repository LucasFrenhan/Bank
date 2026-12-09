using System.Security.Claims;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Endpoints;

/// <summary>Cartão de crédito da PF (specs/014-cartao-credito-cobrancas, US1; contracts/cartoes-cobrancas-api.md). Só transporte.</summary>
internal static class CartoesEndpoints
{
    public const string Grupo = "/api/v1/cartoes";

    public static IEndpointRouteBuilder MapCartoesEndpoints(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(Grupo).WithTags("Cartões")
            .RequireAuthorization(PoliticasIdentidade.UsuarioAutenticado, PoliticasIdentidade.Permissao(Permissao.UsarCartaoCredito));

        grupo.MapPost("/", SolicitarAsync)
            .WithName("SolicitarCartao")
            .WithSummary("Solicita o cartão de crédito escolhendo a bandeira (001 Visa, 002 Mastercard) e, opcionalmente, o limite.")
            .WithDescription("Cada CPF tem no máximo um cartão e a bandeira não muda depois. O cartão é registrado na bandeira; se ela não confirmar, volta com estado pendente-registro e é registrado depois.")
            .Produces<CartaoResposta>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        grupo.MapGet("/meu", ObterAsync)
            .WithName("ObterMeuCartao")
            .WithSummary("Cartão do usuário, com limites; sem número completo nem CVV.")
            .Produces<CartaoResposta>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        grupo.MapGet("/meu/opcoes-parcelamento", ConsultarOpcoesAsync)
            .WithName("ConsultarOpcoesParcelamento")
            .WithSummary("Opções de parcelamento do cartão para um valor: de 1 até 24 parcelas, sem juros até 12x.")
            .WithDescription("Cada opção traz a 1ª parcela, as demais, os juros e o total. As que passam do limite disponível vêm marcadas, mas continuam válidas no pagamento.")
            .Produces<OpcoesParcelamentoResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        grupo.MapGet("/limites", ObterLimites)
            .WithName("ObterLimitesCartao")
            .WithSummary("Faixa do limite do cartão (mínimo, máximo e padrão), para a tela de solicitação.")
            .Produces<LimitesCartaoResposta>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        grupo.MapGet("/meu/dados", ExibirDadosAsync)
            .WithName("ExibirDadosDoCartao")
            .WithSummary("Nome, número, validade e CVV do próprio cartão, para exibição ao titular.")
            .WithDescription("Os dados não são gravados nem guardados em cache (Cache-Control: no-store).")
            .Produces<DadosCartaoResposta>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> SolicitarAsync(SolicitarCartaoRequisicao requisicao, ClaimsPrincipal usuario, SolicitarCartao casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new SolicitarCartaoComando(usuarioId, requisicao.Bandeira, requisicao.Limite), cancellationToken);
        return resultado.Sucesso
            ? TypedResults.Created((string?)null, CartaoResposta.De(resultado.Valor))
            : resultado.ParaProblema();
    }

    private static Microsoft.AspNetCore.Http.HttpResults.Ok<LimitesCartaoResposta> ObterLimites(IOptionsMonitor<CartoesOptions> opcoes)
    {
        var configuracao = opcoes.CurrentValue;
        return TypedResults.Ok(new LimitesCartaoResposta(configuracao.LimiteMinimo, configuracao.LimiteMaximo, configuracao.LimitePadrao, "BRL"));
    }

    private static async Task<IResult> ObterAsync(ClaimsPrincipal usuario, ObterMeuCartao casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(usuarioId, cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(CartaoResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    private static async Task<IResult> ConsultarOpcoesAsync(string? valor, ClaimsPrincipal usuario, ConsultarOpcoesParcelamento casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(usuarioId, valor, cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(OpcoesParcelamentoResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    private static async Task<IResult> ExibirDadosAsync(HttpContext http, ClaimsPrincipal usuario, ExibirDadosCartao casoDeUso, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(usuarioId, cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(DadosCartaoResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    /// <param name="Limite">Opcional; sem ele, vale o limite padrão (specs/025-bandeira-externa, FR-012).</param>
    public sealed record SolicitarCartaoRequisicao(string? Bandeira, decimal? Limite = null);

    /// <summary>Faixa do limite para a tela de solicitação (specs/025-bandeira-externa, R14).</summary>
    public sealed record LimitesCartaoResposta(decimal Minimo, decimal Maximo, decimal Padrao, string Moeda);

    public sealed record CartaoResposta(
        Guid CartaoId,
        BandeiraResposta Bandeira,
        string NomeImpresso,
        string UltimosDigitos,
        string Validade,
        decimal LimiteTotal,
        decimal LimiteDisponivel,
        decimal ComprasALancar,
        DateTimeOffset CriadoEm,
        string Estado)
    {
        public static CartaoResposta De(MeuCartao meuCartao)
        {
            ArgumentNullException.ThrowIfNull(meuCartao);

            var cartao = meuCartao.Cartao;
            return new CartaoResposta(
                cartao.Id.Valor,
                RespostaDe(meuCartao.Bandeira),
                cartao.NomeImpresso,
                cartao.UltimosDigitos,
                cartao.Validade.ToString(),
                cartao.LimiteTotal,
                cartao.LimiteDisponivelInformado,
                meuCartao.ComprasALancar,
                cartao.CriadoEm,
                cartao.Estado == EstadoCartao.Ativo ? "ativo" : "pendente-registro");
        }
    }

    /// <summary>Opções de parcelamento (specs/026-parcelamento-compras, contracts/bank-api.md).</summary>
    public sealed record OpcoesParcelamentoResposta(decimal Valor, string Moeda, decimal? LimiteDisponivel, IReadOnlyList<OpcaoParcelamentoResposta> Opcoes)
    {
        public static OpcoesParcelamentoResposta De(OpcoesDoCartao opcoes)
        {
            ArgumentNullException.ThrowIfNull(opcoes);
            return new OpcoesParcelamentoResposta(
                opcoes.Valor,
                "BRL",
                opcoes.LimiteDisponivel,
                [.. opcoes.Opcoes.Select(o => new OpcaoParcelamentoResposta(
                    o.Plano.Parcelas, o.Plano.ValorPrimeiraParcela, o.Plano.ValorDemaisParcelas, o.Plano.JurosPercentual, o.Plano.Total, o.AcimaDoLimiteDisponivel))]);
        }
    }

    public sealed record OpcaoParcelamentoResposta(
        int Parcelas, decimal ValorPrimeiraParcela, decimal ValorDemaisParcelas, decimal JurosPercentual, decimal Total, bool AcimaDoLimiteDisponivel);

    /// <summary>Única resposta com os dados completos; o texto do registro sai mascarado (research R2).</summary>
    public sealed record DadosCartaoResposta(string NomeImpresso, string Numero, string Validade, string Cvv, BandeiraResposta Bandeira)
    {
        public static DadosCartaoResposta De(DadosCompletosCartao dados)
        {
            ArgumentNullException.ThrowIfNull(dados);
            return new DadosCartaoResposta(dados.NomeImpresso, dados.Numero.Valor, dados.Validade.ToString(), dados.Cvv.Valor, RespostaDe(dados.Bandeira));
        }

        public override string ToString() => $"{nameof(DadosCartaoResposta)} {{ *** }}";
    }

    /// <summary>Bandeira no formato HTTP do contrato de Cartões (specs/021-modulo-cartoes, research R14).</summary>
    private static BandeiraResposta RespostaDe(Bandeira bandeira)
    {
        ArgumentNullException.ThrowIfNull(bandeira);
        return new BandeiraResposta(bandeira.Codigo, bandeira.Nome);
    }
}
