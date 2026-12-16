using System.Security.Claims;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;

namespace Bank.Modulos.Cobrancas.Endpoints;

/// <summary>
/// Cobranças da PJ e pagamento com cartão da PF (specs/014-cartao-credito-cobrancas, US2 e US3;
/// contracts/cartoes-cobrancas-api.md) e código curto (specs/015, contrato 1.1.0). Só transporte.
/// </summary>
internal static class CobrancasEndpoints
{
    public const string Grupo = "/api/v1/cobrancas";

    public static IEndpointRouteBuilder MapCobrancasEndpoints(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(Grupo).WithTags("Cobranças");
        string[] politicasLojista = [PoliticasIdentidade.UsuarioAutenticado, PoliticasIdentidade.Permissao(Permissao.GerarCobrancaCartao)];
        string[] politicasPagador = [PoliticasIdentidade.UsuarioAutenticado, PoliticasIdentidade.Permissao(Permissao.PagarCobrancaCartao)];

        grupo.MapPost("/", EmitirAsync)
            .RequireAuthorization(politicasLojista)
            .WithName("EmitirCobranca")
            .WithSummary("Emite uma cobrança na carteira do lojista (PJ).")
            .WithDescription("Com destinatarioDocumento (CPF de uma PF com cartão de crédito ativo), a cobrança é direcionada: só o lojista e a destinatária a veem, e ela é avisada na caixa de notificações (specs/028-notificacoes-clientes). prazoDias (1 a 30, padrão 7) define até quando ela vale, no horário de Brasília; depois disso, ela aparece como Expirada. Sem destinatarioDocumento, a cobrança é por link, sem prazo: informar prazoDias é erro de validação.")
            .Produces<CobrancaResposta>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        // Rota literal: tem precedência sobre /{cobrancaId}.
        grupo.MapGet("/minhas", ListarMinhasAsync)
            .RequireAuthorization(politicasLojista)
            .WithName("ListarMinhasCobrancas")
            .WithSummary("Cobranças emitidas pelo lojista, das mais novas para as mais antigas.")
            .Produces<PaginaCobrancasResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        // Rota literal, como /minhas (specs/030-cobrancas-recebidas, R6).
        grupo.MapGet("/recebidas", ListarRecebidasAsync)
            .RequireAuthorization(politicasPagador)
            .WithName("ListarCobrancasRecebidas")
            .WithSummary("Cobranças direcionadas à pessoa física do token, das mais novas para as mais antigas.")
            .WithDescription("status: Pendente, Paga, Cancelada, Recusada ou Expirada; ausente, todas. A pendente com o prazo encerrado aparece como Expirada. A cobrança por link não aparece, mesmo paga pela pessoa.")
            .Produces<PaginaCobrancasResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        grupo.MapGet("/codigo/{codigo}", ConsultarPorCodigoAsync)
            .RequireAuthorization(PoliticasIdentidade.UsuarioAutenticado)
            .WithName("ConsultarCobrancaPorCodigo")
            .WithSummary("Dados de uma cobrança pelo código curto do link (XXXX-XXXX).")
            .WithDescription("Aceita minúsculas, espaços e o código sem hífen. Mesma resposta e visibilidade da consulta pelo identificador; código malformado ou inexistente = 404.")
            .Produces<CobrancaResposta>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        grupo.MapGet("/{cobrancaId}", ConsultarAsync)
            .RequireAuthorization(PoliticasIdentidade.UsuarioAutenticado)
            .WithName("ConsultarCobranca")
            .WithSummary("Dados de uma cobrança, para quem vai pagar ou para o emissor.")
            .WithDescription("pagamento só aparece para o emissor e o pagador; ultimaRecusa, só para o emissor. Cobrança direcionada: só o emissor e a destinatária a veem; para os outros, 404.")
            .Produces<CobrancaResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        grupo.MapPost("/{cobrancaId}/cancelar", CancelarAsync)
            .RequireAuthorization(politicasLojista)
            .WithName("CancelarCobranca")
            .WithSummary("Cancela uma cobrança pendente do próprio lojista.")
            .Produces<CobrancaResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        grupo.MapPost("/{cobrancaId}/estorno", SolicitarEstornoAsync)
            .RequireAuthorization(politicasLojista)
            .WithName("SolicitarEstornoCobranca")
            .WithSummary("Pede o estorno de uma cobrança paga com cartão, até 30 dias depois da compra (specs/027-pagamento-parcial-estorno).")
            .WithDescription("A bandeira decide depois: a resposta 202 traz a cobrança com o estorno AguardandoBandeira. Com o recebível pendente, ele é suspenso; se o cobrador já recebeu, o valor recebido é debitado da carteira (422 saldo-insuficiente sem saldo). 409 cobranca-nao-estornavel ou estorno-ja-existente; 422 prazo-estorno-encerrado.")
            .ComChaveIdempotencia("UUID gerado pelo cliente; reenvios com a mesma chave devolvem o estorno original.")
            .Produces<CobrancaResposta>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        grupo.MapPost("/{cobrancaId}/pagar", PagarAsync)
            .RequireAuthorization(politicasPagador)
            .WithName("PagarCobranca")
            .WithSummary("Paga uma cobrança com o cartão One Bank do próprio pagador (PF), com idempotência.")
            .WithDescription("A bandeira externa decide (specs/025-bandeira-externa). Recusas com 422: cartao-nao-autorizado, cartao-bloqueado-fatura-vencida, limite-cartao-insuficiente, cartao-pendente-registro, cartao-bloqueado ou recusada-pela-bandeira. Sem resposta da bandeira, 503 servico-pagamento-indisponivel com Retry-After: 5; repetir com a mesma chave consulta de novo. A recusa mantém a cobrança pendente e não consome a chave. Cobrança direcionada: 404 para terceiros e 409 cobranca-direcionada para a destinatária, que a aprova com o próprio cartão.")
            .ComChaveIdempotencia("UUID gerado pelo cliente; reenvios com a mesma chave devolvem o pagamento original.")
            .Produces<PagamentoResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // Aprovação da cobrança direcionada com o cartão da destinatária (specs/028-notificacoes-clientes, R7).
        grupo.MapPost("/{cobrancaId}/aprovar", AprovarAsync)
            .RequireAuthorization(politicasPagador)
            .WithName("AprovarCobranca")
            .WithSummary("Aprova uma cobrança direcionada com o cartão One Bank da própria destinatária (PF), sem digitar os dados, com idempotência.")
            .WithDescription("Só a destinatária: para os outros, e para a cobrança por link, 404. Corpo opcional { \"parcelas\" } (à vista quando ausente). Recusas com 422, como no /pagar, e também sem-cartao-credito e cartao-vencido. Sem resposta da bandeira, 503 servico-pagamento-indisponivel; repetir com a mesma chave consulta de novo. Mesma chave com outras parcelas: 409 idempotencia-divergente.")
            .ComChaveIdempotencia("UUID gerado pelo cliente; reenvios com a mesma chave devolvem a aprovação original.")
            .Produces<PagamentoResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // Recusa da cobrança direcionada (specs/030-cobrancas-recebidas, R5).
        grupo.MapPost("/{cobrancaId}/recusar", RecusarAsync)
            .RequireAuthorization(politicasPagador)
            .WithName("RecusarCobranca")
            .WithSummary("Recusa uma cobrança direcionada pendente, em definitivo, pela própria destinatária (PF).")
            .WithDescription("Sem corpo. O lojista é avisado na caixa de notificações. Para os outros, e para a cobrança por link, 404. Paga, recusada, cancelada ou com o prazo encerrado: 409 cobranca-nao-pendente.")
            .Produces<CobrancaResposta>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> EmitirAsync(EmitirCobrancaRequisicao requisicao, ClaimsPrincipal usuario, EmitirCobranca casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new EmitirCobrancaComando(usuarioId, requisicao.Valor, requisicao.Descricao, requisicao.DestinatarioDocumento, requisicao.PrazoDias), cancellationToken);
        return resultado.Sucesso
            ? TypedResults.Created((string?)null, CobrancaResposta.De(resultado.Valor))
            : resultado.ParaProblema();
    }

    private static async Task<IResult> ListarMinhasAsync(
        [FromQuery] string? status,
        [FromQuery] string? pagina,
        [FromQuery] string? tamanhoPagina,
        ClaimsPrincipal usuario,
        ListarMinhasCobrancas casoDeUso,
        CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        return Pagina(await casoDeUso.ExecutarAsync(new ListarMinhasCobrancasConsulta(usuarioId, status, pagina, tamanhoPagina), cancellationToken));
    }

    private static async Task<IResult> ListarRecebidasAsync(
        [FromQuery] string? status,
        [FromQuery] string? pagina,
        [FromQuery] string? tamanhoPagina,
        ClaimsPrincipal usuario,
        ListarCobrancasRecebidas casoDeUso,
        CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        return Pagina(await casoDeUso.ExecutarAsync(new ListarCobrancasRecebidasConsulta(usuarioId, status, pagina, tamanhoPagina), cancellationToken));
    }

    private static IResult Pagina(Resultado<PaginaDe<DetalheCobranca>> resultado) => resultado.Sucesso
        ? TypedResults.Ok(new PaginaCobrancasResposta(
            [.. resultado.Valor.Itens.Select(CobrancaResposta.De)], resultado.Valor.PaginaAtual, resultado.Valor.TamanhoPagina, resultado.Valor.TotalItens))
        : resultado.ParaProblema();

    private static async Task<IResult> ConsultarAsync(string cobrancaId, ClaimsPrincipal usuario, ConsultarCobranca casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new ConsultarCobrancaConsulta(usuarioId, cobrancaId), cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(CobrancaResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    private static async Task<IResult> ConsultarPorCodigoAsync(string codigo, ClaimsPrincipal usuario, ConsultarCobrancaPorCodigo casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new ConsultarCobrancaPorCodigoConsulta(usuarioId, codigo), cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(CobrancaResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    private static async Task<IResult> CancelarAsync(string cobrancaId, ClaimsPrincipal usuario, CancelarCobranca casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new CancelarCobrancaComando(usuarioId, cobrancaId), cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(CobrancaResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    private static async Task<IResult> SolicitarEstornoAsync(
        string cobrancaId,
        [FromHeader(Name = EndpointsIdempotentes.CabecalhoIdempotencia)] string? chaveIdempotencia,
        ClaimsPrincipal usuario,
        SolicitarEstorno casoDeUso,
        CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new SolicitarEstornoComando(usuarioId, cobrancaId, chaveIdempotencia), cancellationToken);
        return resultado.Sucesso ? TypedResults.Accepted((string?)null, CobrancaResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    private static async Task<IResult> PagarAsync(
        string cobrancaId,
        [FromHeader(Name = EndpointsIdempotentes.CabecalhoIdempotencia)] string? chaveIdempotencia,
        PagarCobrancaRequisicao requisicao,
        ClaimsPrincipal usuario,
        PagarCobranca casoDeUso,
        IConsultasCartoes catalogo,
        CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(
            new PagarCobrancaComando(usuarioId, cobrancaId, chaveIdempotencia, requisicao.NomeTitularCartao, requisicao.NumeroCartao, requisicao.Validade, requisicao.Cvv, requisicao.Parcelas),
            cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(PagamentoResposta.De(resultado.Valor.Pagamento, catalogo)) : resultado.ParaProblema();
    }

    private static async Task<IResult> AprovarAsync(
        string cobrancaId,
        [FromHeader(Name = EndpointsIdempotentes.CabecalhoIdempotencia)] string? chaveIdempotencia,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AprovarCobrancaRequisicao? requisicao,
        ClaimsPrincipal usuario,
        AprovarCobranca casoDeUso,
        IConsultasCartoes catalogo,
        CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(
            new AprovarCobrancaComando(usuarioId, cobrancaId, chaveIdempotencia, requisicao?.Parcelas), cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(PagamentoResposta.De(resultado.Valor.Pagamento, catalogo)) : resultado.ParaProblema();
    }

    private static async Task<IResult> RecusarAsync(string cobrancaId, ClaimsPrincipal usuario, RecusarCobranca casoDeUso, CancellationToken cancellationToken)
    {
        if (!usuario.TentarObterUsuarioId(out var usuarioId))
        {
            return TypedResults.Forbid();
        }

        var resultado = await casoDeUso.ExecutarAsync(new RecusarCobrancaComando(usuarioId, cobrancaId), cancellationToken);
        return resultado.Sucesso ? TypedResults.Ok(CobrancaResposta.De(resultado.Valor)) : resultado.ParaProblema();
    }

    /// <summary>Corpo opcional da aprovação: ausente, à vista (specs/028-notificacoes-clientes, R7).</summary>
    public sealed record AprovarCobrancaRequisicao(int? Parcelas = null);

    /// <summary>
    /// Campos opcionais: ausências e valores inválidos viram erros por campo. <paramref name="DestinatarioDocumento"/>
    /// ausente: cobrança por link (specs/028-notificacoes-clientes, FR-025). <paramref name="PrazoDias"/> só vale com o
    /// destinatário; ausente, 7 dias (specs/030-cobrancas-recebidas, FR-001).
    /// </summary>
    public sealed record EmitirCobrancaRequisicao(decimal? Valor, string? Descricao, string? DestinatarioDocumento = null, int? PrazoDias = null);

    /// <summary>
    /// Dados do cartão, nunca gravados; o texto do registro não os mostra (research R2). <paramref name="Parcelas"/> é
    /// opcional: ausente, à vista (specs/026-parcelamento-compras, FR-006).
    /// </summary>
    public sealed record PagarCobrancaRequisicao(string? NomeTitularCartao, string? NumeroCartao, string? Validade, string? Cvv, int? Parcelas = null)
    {
        public override string ToString() => $"{nameof(PagarCobrancaRequisicao)} {{ *** }}";
    }

    public sealed record LojistaResposta(Guid UsuarioId, string Nome, string Documento);

    /// <summary>
    /// Destinatária da cobrança direcionada, com o documento mascarado (specs/028-notificacoes-clientes, FR-029). Nome
    /// próprio no OpenAPI: como <c>DestinatarioResposta</c>, colidia com o esquema de Transferências e o documento
    /// descrevia o campo errado (corrigido na specs/029-notificacoes-frontend; o JSON não muda).
    /// </summary>
    public sealed record DestinatarioCobrancaResposta(Guid UsuarioId, string Nome, string Documento);

    public sealed record PagamentoDaCobrancaResposta(BandeiraResposta Bandeira, string UltimosDigitosCartao, string CodigoAutorizacao);

    public sealed record UltimaRecusaResposta(string Motivo, DateTimeOffset Em);

    /// <summary>Estorno mais recente (specs/027-pagamento-parcial-estorno); <c>valorDebitado</c> só para o emissor.</summary>
    public sealed record EstornoCobrancaResposta(
        string Estado, string Origem, string? Motivo, DateTimeOffset SolicitadoEm, DateTimeOffset? DecididoEm, decimal? ValorDebitado);

    /// <summary>Só para o emissor: se o estorno pode ser pedido agora e quanto seria debitado.</summary>
    public sealed record EstornoDisponivelResposta(bool Disponivel, string? Motivo, decimal? ValorADebitar);

    /// <summary>
    /// <paramref name="Status"/> já considera o prazo. <paramref name="ValidaAte"/> é o último dia da direcionada, em Brasília,
    /// e <paramref name="RecusadaEm"/>, a recusa pela destinatária (specs/030-cobrancas-recebidas, contracts/bank-api.md).
    /// </summary>
    public sealed record CobrancaResposta(
        Guid CobrancaId,
        string Codigo,
        LojistaResposta Lojista,
        decimal Valor,
        string Descricao,
        string Status,
        DateTimeOffset CriadoEm,
        DateTimeOffset? PagaEm,
        DateTimeOffset? CanceladaEm,
        PagamentoDaCobrancaResposta? Pagamento,
        UltimaRecusaResposta? UltimaRecusa,
        EstornoCobrancaResposta? Estorno = null,
        EstornoDisponivelResposta? EstornoDisponivel = null,
        string Tipo = CobrancaResposta.TipoLink,
        DestinatarioCobrancaResposta? Destinatario = null,
        DateOnly? ValidaAte = null,
        DateTimeOffset? RecusadaEm = null)
    {
        /// <summary>Valores de <see cref="Tipo"/> (specs/028-notificacoes-clientes, contracts/bank-api.md §2).</summary>
        public const string TipoLink = "link";

        public const string TipoDirecionada = "direcionada";

        public static CobrancaResposta De(DetalheCobranca detalhe)
        {
            ArgumentNullException.ThrowIfNull(detalhe);

            var dados = detalhe.Dados;
            return new CobrancaResposta(
                dados.CobrancaId.Valor,
                dados.Codigo.ToString(),
                new LojistaResposta(dados.LojistaUsuarioId.Valor, dados.LojistaNome, dados.LojistaDocumento),
                dados.Valor,
                dados.Descricao,
                dados.Status.ToString(),
                dados.CriadoEm,
                dados.PagaEm,
                dados.CanceladaEm,
                detalhe.Pagamento is { } p ? new PagamentoDaCobrancaResposta(p.Bandeira, p.UltimosDigitosCartao, p.CodigoAutorizacao) : null,
                detalhe.UltimaRecusa is { } r ? new UltimaRecusaResposta(r.Motivo.ToString(), r.Em) : null,
                detalhe.Estorno is { } e
                    ? new EstornoCobrancaResposta(e.Estado.ToString(), e.Origem.ToString(), e.Motivo, e.SolicitadoEm, e.DecididoEm, e.ValorDebitado)
                    : null,
                detalhe.EstornoDisponivel is { } d ? new EstornoDisponivelResposta(d.Disponivel, d.Motivo, d.ValorADebitar) : null,
                dados.DestinatarioUsuarioId is null ? TipoLink : TipoDirecionada,
                dados.Destinatario is { } destinatario
                    ? new DestinatarioCobrancaResposta(destinatario.UsuarioId.Valor, destinatario.Nome, destinatario.DocumentoMascarado)
                    : null,
                dados.ValidaAte,
                dados.RecusadaEm);
        }
    }

    public sealed record PaginaCobrancasResposta(IReadOnlyList<CobrancaResposta> Itens, int PaginaAtual, int TamanhoPagina, int TotalItens);

    public sealed record PagamentoResposta(
        Guid CobrancaId,
        string Status,
        decimal Valor,
        BandeiraResposta Bandeira,
        string UltimosDigitosCartao,
        string CodigoAutorizacao,
        string LojistaNome,
        DateTimeOffset PagaEm,
        int Parcelas,
        decimal Total)
    {
        public static PagamentoResposta De(PagamentoAprovado pagamento, IConsultasCartoes catalogo)
        {
            ArgumentNullException.ThrowIfNull(pagamento);
            ArgumentNullException.ThrowIfNull(catalogo);

            return new PagamentoResposta(
                pagamento.CobrancaId.Valor,
                nameof(StatusCobranca.Paga),
                pagamento.Valor,
                catalogo.ObterBandeira(pagamento.CodigoBandeira)!,
                pagamento.UltimosDigitos,
                pagamento.CodigoAutorizacao,
                pagamento.LojistaNome,
                pagamento.PagaEm,
                pagamento.Parcelas,
                pagamento.Total);
        }
    }
}
