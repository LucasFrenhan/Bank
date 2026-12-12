using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Authentication;
using System.Text.Json;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Domain;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.Timeout;
using static Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna.ContratoBandeira;

namespace Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;

/// <summary>
/// Cliente HTTP da bandeira externa (specs/025-bandeira-externa, contracts/bandeira-api.md; R5, R10 a R12). A
/// resiliência (tempo, nova tentativa, circuito) e o TLS vêm do pipeline do <c>HttpClient</c> (<c>ModuloCartoes</c>);
/// aqui só se monta a requisição e se interpreta a resposta. Toda falha vira <see cref="BandeiraIndisponivel"/>.
/// O número vai só no corpo, nunca na URL nem em cabeçalho; nenhum corpo é escrito em log.
/// </summary>
internal sealed partial class ClienteBandeira(HttpClient http, MetricasCartoes metricas, ILogger<ClienteBandeira> logger) : IBandeira
{
    public const string NomeCliente = "bandeira";

    private const string Sucesso = "sucesso";
    private const string Recusa = "recusa";
    private const string Indisponivel = "indisponivel";

    public Task<RespostaBandeira> RegistrarAsync(PedidoRegistroBandeira pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var corpo = new RegistroRequisicao(
            pedido.Numero.Valor, pedido.Rede, pedido.Validade, pedido.LimiteTotal, pedido.LimiteUtilizado, Moeda, pedido.FaturasEmAtraso);
        return ChamarAsync("registrar", HttpMethod.Post, "v1/cartoes", corpo, pedido.ChaveIdempotencia, async resposta =>
        {
            if (resposta.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.OK))
            {
                return null;
            }

            var cartao = await LerAsync<CartaoResposta>(resposta, cancellationToken);
            return new CartaoRegistradoNaBandeira(CartaoBandeiraId.De(cartao.CartaoId), Limite(cartao.Limite));
        }, cancellationToken);
    }

    public Task<RespostaBandeira> AutorizarAsync(PedidoAutorizacaoBandeira pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var corpo = new AutorizacaoRequisicao(pedido.Numero.Valor, pedido.Validade, pedido.Valor, Moeda, pedido.Estabelecimento, pedido.Parcelas);
        return ChamarAsync("autorizar", HttpMethod.Post, "v1/autorizacoes", corpo, pedido.ChaveIdempotencia, async resposta =>
        {
            if (resposta.StatusCode != HttpStatusCode.OK)
            {
                return null;
            }

            var decisao = await LerAsync<AutorizacaoResposta>(resposta, cancellationToken);
            return decisao.Resultado switch
            {
                "aprovada" when decisao is { CodigoAutorizacao: { } codigo, CartaoId: { } cartaoId, Limite: { } limite } =>
                    new CompraAprovadaNaBandeira(AutorizacaoBandeiraId.De(decisao.AutorizacaoId), codigo, CartaoBandeiraId.De(cartaoId), Limite(limite)),
                "recusada" when !string.IsNullOrWhiteSpace(decisao.Motivo) =>
                    new CompraRecusadaNaBandeira(
                        decisao.Motivo, decisao.CartaoId is { } id ? CartaoBandeiraId.De(id) : null, decisao.Limite is { } l ? Limite(l) : null),
                _ => null,
            };
        }, cancellationToken);
    }

    public Task<RespostaBandeira> ConfirmarAsync(AutorizacaoBandeiraId autorizacao, CancellationToken cancellationToken) =>
        ChamarAsync("confirmar", HttpMethod.Post, $"v1/autorizacoes/{autorizacao.Valor}/confirmacao", null, null, async resposta =>
        {
            if (resposta.StatusCode != HttpStatusCode.OK)
            {
                return null;
            }

            var confirmacao = await LerAsync<ConfirmacaoResposta>(resposta, cancellationToken);
            return new ReservaConfirmadaNaBandeira(Limite(confirmacao.Limite), confirmacao.Tardia);
        }, cancellationToken);

    public Task<RespostaBandeira> InformarPagamentoFaturaAsync(CartaoBandeiraId cartao, FaturaId fatura, decimal valor, CancellationToken cancellationToken) =>
        ChamarAsync(
            "pagamento_fatura", HttpMethod.Post, $"v1/cartoes/{cartao.Valor}/pagamentos-fatura",
            new PagamentoFaturaRequisicao(fatura.Valor, valor, Moeda), fatura.Valor, async resposta =>
            {
                if (resposta.StatusCode == HttpStatusCode.UnprocessableEntity
                    && (await LerAsync<ProblemaResposta>(resposta, cancellationToken)).Type is { } tipo
                    && tipo.EndsWith(":liberacao-acima-do-utilizado", StringComparison.Ordinal))
                {
                    return new LiberacaoRecusadaPelaBandeira("liberacao-acima-do-utilizado");
                }

                if (resposta.StatusCode != HttpStatusCode.OK)
                {
                    return null;
                }

                var aviso = await LerAsync<PagamentoFaturaResposta>(resposta, cancellationToken);
                return new AvisoAplicadoNaBandeira(Limite(aviso.Limite), aviso.Inadimplente);
            }, cancellationToken);

    public Task<RespostaBandeira> InformarInadimplenciaAsync(CartaoBandeiraId cartao, FaturaId fatura, CancellationToken cancellationToken) =>
        ChamarAsync(
            "inadimplencia", HttpMethod.Post, $"v1/cartoes/{cartao.Valor}/inadimplencias",
            new InadimplenciaRequisicao(fatura.Valor), fatura.Valor, async resposta =>
            {
                if (resposta.StatusCode != HttpStatusCode.OK)
                {
                    return null;
                }

                var aviso = await LerAsync<InadimplenciaResposta>(resposta, cancellationToken);
                return new AvisoAplicadoNaBandeira(Limite(aviso.Limite), aviso.Inadimplente);
            }, cancellationToken);

    public Task<RespostaBandeira> SolicitarEstornoAsync(AutorizacaoBandeiraId autorizacao, EstornoId estorno, CancellationToken cancellationToken) =>
        ChamarAsync("estorno", HttpMethod.Post, $"v1/autorizacoes/{autorizacao.Valor}/estornos", null, estorno.Valor, async resposta =>
        {
            if (resposta.StatusCode == HttpStatusCode.NotFound
                && await TipoDoProblemaAsync(resposta, cancellationToken) is { } tipo
                && tipo.EndsWith(":autorizacao-nao-encontrada", StringComparison.Ordinal))
            {
                return new EstornoRecusadoPelaBandeira("autorizacao-nao-encontrada");
            }

            if (resposta.StatusCode != HttpStatusCode.OK)
            {
                return null; // 422 autorizacao-nao-confirmada também: a reserva ainda vai ser confirmada.
            }

            var aceito = await LerAsync<EstornoResposta>(resposta, cancellationToken);
            return aceito.EstornoId == Guid.Empty || string.IsNullOrWhiteSpace(aceito.Situacao)
                ? null
                : new EstornoAceitoNaBandeira(EstornoBandeiraId.De(aceito.EstornoId), aceito.Situacao);
        }, cancellationToken);

    public Task<RespostaBandeira> ListarAvisosEstornoAsync(int limite, CancellationToken cancellationToken) =>
        ChamarAsync("avisos_estorno", HttpMethod.Get, $"v1/estornos/avisos?limite={limite.ToString(System.Globalization.CultureInfo.InvariantCulture)}", null, null, async resposta =>
        {
            if (resposta.StatusCode != HttpStatusCode.OK)
            {
                return null;
            }

            var lista = await LerAsync<AvisosEstornoResposta>(resposta, cancellationToken);
            if (lista.Avisos is null || lista.Avisos.Any(a => a is null || a.AvisoId == Guid.Empty || a.EstornoId == Guid.Empty || a.AutorizacaoId == Guid.Empty
                || a.Tipo is not (AvisoEstornoDaBandeira.Aprovado or AvisoEstornoDaBandeira.Recusado)))
            {
                return null;
            }

            return new AvisosEstornoNaBandeira([.. lista.Avisos.Select(a => new AvisoEstornoDaBandeira(
                AvisoEstornoBandeiraId.De(a.AvisoId), a.Tipo, EstornoBandeiraId.De(a.EstornoId), AutorizacaoBandeiraId.De(a.AutorizacaoId), a.Origem, a.Motivo, a.DecididoEm))]);
        }, cancellationToken);

    public Task<RespostaBandeira> ConfirmarAvisoEstornoAsync(AvisoEstornoBandeiraId aviso, CancellationToken cancellationToken) =>
        ChamarAsync("recebimento_aviso_estorno", HttpMethod.Post, $"v1/estornos/avisos/{aviso.Valor}/recebimento", null, null, resposta =>
            Task.FromResult<RespostaBandeira?>(resposta.StatusCode == HttpStatusCode.NoContent ? new RecebimentoAvisoConfirmado() : null), cancellationToken);

    public Task<RespostaBandeira> LiberarLimiteAsync(CartaoBandeiraId cartao, Guid liberacaoId, decimal valor, CancellationToken cancellationToken) =>
        ChamarAsync(
            "liberacao", HttpMethod.Post, $"v1/cartoes/{cartao.Valor}/liberacoes",
            new LiberacaoRequisicao(liberacaoId, valor, Moeda), liberacaoId, async resposta =>
            {
                if (resposta.StatusCode == HttpStatusCode.UnprocessableEntity
                    && await TipoDoProblemaAsync(resposta, cancellationToken) is { } tipo
                    && tipo.EndsWith(":liberacao-acima-do-utilizado", StringComparison.Ordinal))
                {
                    return new LiberacaoRecusadaPelaBandeira("liberacao-acima-do-utilizado");
                }

                if (resposta.StatusCode != HttpStatusCode.OK)
                {
                    return null;
                }

                var liberacao = await LerAsync<LiberacaoResposta>(resposta, cancellationToken);
                return new LimiteLiberadoNaBandeira(Limite(liberacao.Limite), liberacao.Repetida);
            }, cancellationToken);

    /// <summary>
    /// Envia, interpreta e mede. Uma interpretação nula (status inesperado ou corpo incompleto) e qualquer falha de
    /// transporte viram <see cref="BandeiraIndisponivel"/>; o cancelamento de quem chama continua sendo cancelamento.
    /// </summary>
    private async Task<RespostaBandeira> ChamarAsync(
        string operacao, HttpMethod metodo, string rota, object? corpo, Guid? chave,
        Func<HttpResponseMessage, Task<RespostaBandeira?>> interpretar, CancellationToken cancellationToken)
    {
        var cronometro = Stopwatch.StartNew();
        RespostaBandeira resultado;
        try
        {
            using var requisicao = new HttpRequestMessage(metodo, new Uri(rota, UriKind.Relative));
            if (corpo is not null)
            {
                requisicao.Content = JsonContent.Create(corpo, corpo.GetType(), options: Json);
            }

            if (chave is { } c)
            {
                requisicao.Headers.Add(CabecalhoIdempotencia, c.ToString());
            }

            using var resposta = await http.SendAsync(requisicao, cancellationToken);
            if (resposta.StatusCode == HttpStatusCode.Unauthorized)
            {
                LogCredencialRejeitada(logger, operacao);
            }

            resultado = await interpretar(resposta) ?? new BandeiraIndisponivel($"http-{(int)resposta.StatusCode}");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TimeoutRejectedException
            or BrokenCircuitException or AuthenticationException or JsonException or NotSupportedException)
        {
            resultado = new BandeiraIndisponivel(Causa(ex));
        }

        var classificacao = resultado switch
        {
            BandeiraIndisponivel => Indisponivel,
            CompraRecusadaNaBandeira or LiberacaoRecusadaPelaBandeira or EstornoRecusadoPelaBandeira => Recusa,
            _ => Sucesso,
        };
        metricas.RegistrarChamadaBandeira(operacao, classificacao, cronometro.Elapsed);
        if (resultado is BandeiraIndisponivel indisponivel)
        {
            LogIndisponivel(logger, operacao, indisponivel.Causa);
        }

        return resultado;
    }

    private static async Task<T> LerAsync<T>(HttpResponseMessage resposta, CancellationToken cancellationToken)
        where T : class =>
        await resposta.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? throw new JsonException("Corpo vazio.");

    private static async Task<string?> TipoDoProblemaAsync(HttpResponseMessage resposta, CancellationToken cancellationToken) =>
        (await LerAsync<ProblemaResposta>(resposta, cancellationToken)).Type;

    private static LimiteInformado Limite(LimiteResposta limite) =>
        limite is null ? throw new JsonException("Resposta sem o bloco limite.") : new(limite.Total, limite.Disponivel, limite.Versao);

    private static string Causa(Exception ex) => ex switch
    {
        BrokenCircuitException => "circuito-aberto",
        TimeoutRejectedException or TaskCanceledException => "tempo-esgotado",
        AuthenticationException => "tls",
        HttpRequestException { InnerException: AuthenticationException } => "tls",
        JsonException or NotSupportedException => "json-invalido",
        _ => "rede",
    };

    [LoggerMessage(Level = LogLevel.Error, Message = "Credencial rejeitada pela bandeira na operação {Operacao}: confira Cartoes:Bandeira:ChaveApi")]
    private static partial void LogCredencialRejeitada(ILogger logger, string operacao);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Bandeira indisponível na operação {Operacao}: {Causa}")]
    private static partial void LogIndisponivel(ILogger logger, string operacao, string causa);
}
