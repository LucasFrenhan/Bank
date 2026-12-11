using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;
using Bank.UnitTests.Application;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bank.UnitTests.Infrastructure.Cartoes;

/// <summary><c>HttpMessageHandler</c> falso: guarda as requisições e responde o que o teste mandar.</summary>
internal sealed class HandlerFalso(Func<HttpRequestMessage, string?, HttpResponseMessage> responder) : HttpMessageHandler
{
    public List<(HttpRequestMessage Requisicao, string? Corpo)> Recebidas { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var corpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Recebidas.Add((request, corpo));
        return responder(request, corpo);
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

/// <summary>Cliente da bandeira (specs/025-bandeira-externa, R5, R12; T031).</summary>
public sealed class ClienteBandeiraTests : IDisposable
{
    private const string Chave = "chave-de-teste-0123456789";
    private static readonly NumeroCartao Numero = NumeroCartao.Criar("4000123412341234").Valor;
    private static readonly string Limite = """{ "total": 2000.00, "disponivel": 1700.00, "moeda": "BRL", "versao": 2 }""";

    private readonly MetricasCapturadasBase _metricas = new(f => new MetricasCartoes(f));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _metricas.Dispose();

    private (ClienteBandeira Cliente, HandlerFalso Handler) Cliente(Func<HttpRequestMessage, string?, HttpResponseMessage> responder)
    {
        var handler = new HandlerFalso(responder);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://bandeira.teste/") };
        http.DefaultRequestHeaders.Add("X-Api-Key", Chave);
        return (new ClienteBandeira(http, (MetricasCartoes)_metricas.Instancia, NullLogger<ClienteBandeira>.Instance), handler);
    }

    [Fact]
    public async Task Autorizar_MontaRotaCabecalhosECorpo_ENuncaPoeONumeroNaUrl()
    {
        var chave = Guid.NewGuid();
        var (cliente, handler) = Cliente((_, _) => HandlerFalso.Json(HttpStatusCode.OK,
            $$"""{ "autorizacaoId": "{{Guid.NewGuid()}}", "resultado": "aprovada", "codigoAutorizacao": "A1B2C3", "reservadaAte": "2026-12-01T13:14:00Z", "cartaoId": "{{Guid.NewGuid()}}", "limite": {{Limite}} }"""));

        var resposta = await cliente.AutorizarAsync(new PedidoAutorizacaoBandeira(chave, Numero, "11/31", 300m, "Loja Exemplo", 1), Ct);

        Assert.IsType<CompraAprovadaNaBandeira>(resposta);
        var (requisicao, corpo) = Assert.Single(handler.Recebidas);
        Assert.Equal(("POST", "/v1/autorizacoes"), (requisicao.Method.Method, requisicao.RequestUri!.AbsolutePath));
        Assert.Equal(chave.ToString(), requisicao.Headers.GetValues("Idempotency-Key").Single());
        Assert.Equal(Chave, requisicao.Headers.GetValues("X-Api-Key").Single());
        Assert.DoesNotContain(Numero.Valor, requisicao.RequestUri!.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(requisicao.Headers, h => h.Value.Any(v => v.Contains(Numero.Valor, StringComparison.Ordinal)));
        Assert.Contains("\"valor\":300.00", corpo, StringComparison.Ordinal);
        Assert.Contains("\"moeda\":\"BRL\"", corpo, StringComparison.Ordinal);
        Assert.Contains(_metricas.Medicoes, m => m.Nome == "bank.cartoes.bandeira.duracao" && m.Tags["operacao"] == "autorizar" && m.Tags["resultado"] == "sucesso");
    }

    [Fact]
    public async Task Recusada_ComMotivoDesconhecido_EhPreservada()
    {
        var (cliente, _) = Cliente((_, _) => HandlerFalso.Json(HttpStatusCode.OK,
            $$"""{ "autorizacaoId": "{{Guid.NewGuid()}}", "resultado": "recusada", "motivo": "motivo-novo" }"""));

        var resposta = await cliente.AutorizarAsync(new PedidoAutorizacaoBandeira(Guid.NewGuid(), Numero, "11/31", 1m, "Loja", 1), Ct);

        Assert.Equal("motivo-novo", Assert.IsType<CompraRecusadaNaBandeira>(resposta).Codigo);
        Assert.Contains(_metricas.Medicoes, m => m.Tags.GetValueOrDefault("resultado") == "recusa");
    }

    public static TheoryData<int> StatusDeFalha() => [401, 404, 409, 422, 500, 503];

    [Theory]
    [MemberData(nameof(StatusDeFalha))]
    public async Task StatusInesperado_ViraIndisponivel(int status)
    {
        var (cliente, _) = Cliente((_, _) => HandlerFalso.Json((HttpStatusCode)status, """{ "type": "urn:bandeira:problema:x" }"""));

        var resposta = await cliente.AutorizarAsync(new PedidoAutorizacaoBandeira(Guid.NewGuid(), Numero, "11/31", 1m, "Loja", 1), Ct);

        Assert.Equal($"http-{status}", Assert.IsType<BandeiraIndisponivel>(resposta).Causa);
        Assert.Contains(_metricas.Medicoes, m => m.Tags.GetValueOrDefault("resultado") == "indisponivel");
    }

    [Fact]
    public async Task JsonInvalido_EFalhaDeRede_ViramIndisponivel()
    {
        var (invalido, _) = Cliente((_, _) => HandlerFalso.Json(HttpStatusCode.OK, "{ não é json"));
        var (semRede, _) = Cliente((_, _) => throw new HttpRequestException("fora do ar"));

        Assert.Equal("json-invalido", Assert.IsType<BandeiraIndisponivel>(await invalido.ConfirmarAsync(AutorizacaoBandeiraId.De(Guid.NewGuid()), Ct)).Causa);
        Assert.Equal("rede", Assert.IsType<BandeiraIndisponivel>(await semRede.RegistrarAsync(
            new PedidoRegistroBandeira(Guid.NewGuid(), Numero, "visa", "11/31", 1000m, 0m, []), Ct)).Causa);
    }

    [Fact]
    public async Task PagamentoFatura_422LiberacaoAcimaDoUtilizado_EhReconhecido()
    {
        var fatura = FaturaId.Novo(DateTimeOffset.UtcNow);
        var (cliente, handler) = Cliente((_, _) => HandlerFalso.Json(HttpStatusCode.UnprocessableEntity,
            """{ "type": "urn:bandeira:problema:liberacao-acima-do-utilizado", "status": 422 }"""));

        var resposta = await cliente.InformarPagamentoFaturaAsync(CartaoBandeiraId.De(Guid.NewGuid()), fatura, 800m, Ct);

        Assert.IsType<LiberacaoRecusadaPelaBandeira>(resposta);
        Assert.Equal(fatura.Valor.ToString(), Assert.Single(handler.Recebidas).Requisicao.Headers.GetValues("Idempotency-Key").Single());
    }

    /// <summary>Pedido de estorno (specs/027-pagamento-parcial-estorno, contracts/bandeira-api.md; T063).</summary>
    [Fact]
    public async Task SolicitarEstorno_RotaChaveSemCorpo_EAceito()
    {
        var (autorizacao, estorno, idNaBandeira) = (AutorizacaoBandeiraId.De(Guid.NewGuid()), EstornoId.Novo(DateTimeOffset.UtcNow), Guid.NewGuid());
        var (cliente, handler) = Cliente((_, _) => HandlerFalso.Json(HttpStatusCode.OK,
            $$"""{ "estornoId": "{{idNaBandeira}}", "autorizacaoId": "{{autorizacao.Valor}}", "situacao": "pendente" }"""));

        var resposta = await cliente.SolicitarEstornoAsync(autorizacao, estorno, Ct);

        Assert.Equal(new EstornoAceitoNaBandeira(EstornoBandeiraId.De(idNaBandeira), "pendente"), resposta);
        var (requisicao, corpo) = Assert.Single(handler.Recebidas);
        Assert.Equal(("POST", $"/v1/autorizacoes/{autorizacao.Valor}/estornos"), (requisicao.Method.Method, requisicao.RequestUri!.AbsolutePath));
        Assert.Equal(estorno.Valor.ToString(), requisicao.Headers.GetValues("Idempotency-Key").Single());
        Assert.Null(corpo);
        Assert.Contains(_metricas.Medicoes, m => m.Tags.GetValueOrDefault("operacao") == "estorno" && m.Tags["resultado"] == "sucesso");
    }

    [Theory]
    [InlineData(404, "urn:bandeira:problema:autorizacao-nao-encontrada", true)]
    [InlineData(404, "urn:bandeira:problema:outro", false)]
    [InlineData(422, "urn:bandeira:problema:autorizacao-nao-confirmada", false)]
    public async Task SolicitarEstorno_AutorizacaoInexistenteRecusada_DemaisIndisponivel(int status, string tipo, bool recusado)
    {
        var (cliente, _) = Cliente((_, _) => HandlerFalso.Json((HttpStatusCode)status, $$"""{ "type": "{{tipo}}", "status": {{status}} }"""));

        var resposta = await cliente.SolicitarEstornoAsync(AutorizacaoBandeiraId.De(Guid.NewGuid()), EstornoId.Novo(DateTimeOffset.UtcNow), Ct);

        if (recusado)
        {
            Assert.Equal("autorizacao-nao-encontrada", Assert.IsType<EstornoRecusadoPelaBandeira>(resposta).Codigo);
        }
        else
        {
            Assert.IsType<BandeiraIndisponivel>(resposta);
        }
    }

    [Fact]
    public async Task ListarAvisosEstorno_LeOsAvisos_ComLimiteNaQuery()
    {
        var (aviso, estorno, autorizacao) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (cliente, handler) = Cliente((_, _) => HandlerFalso.Json(HttpStatusCode.OK,
            $$"""{ "avisos": [ { "avisoId": "{{aviso}}", "tipo": "estorno-recusado", "estornoId": "{{estorno}}", "autorizacaoId": "{{autorizacao}}", "origem": "emissor", "motivo": "Prazo da loja", "decididoEm": "2026-12-11T13:00:00Z" } ] }"""));

        var resposta = Assert.IsType<AvisosEstornoNaBandeira>(await cliente.ListarAvisosEstornoAsync(25, Ct));

        var lido = Assert.Single(resposta.Avisos);
        Assert.Equal(
            new AvisoEstornoDaBandeira(AvisoEstornoBandeiraId.De(aviso), AvisoEstornoDaBandeira.Recusado, EstornoBandeiraId.De(estorno), AutorizacaoBandeiraId.De(autorizacao),
                "emissor", "Prazo da loja", new DateTimeOffset(2026, 12, 11, 13, 0, 0, TimeSpan.Zero)),
            lido);
        var requisicao = Assert.Single(handler.Recebidas).Requisicao;
        Assert.Equal(("GET", "/v1/estornos/avisos?limite=25"), (requisicao.Method.Method, requisicao.RequestUri!.PathAndQuery));
        Assert.False(requisicao.Headers.Contains("Idempotency-Key"));
    }

    [Fact]
    public async Task ListarAvisosEstorno_TipoDesconhecido_Indisponivel()
    {
        var (cliente, _) = Cliente((_, _) => HandlerFalso.Json(HttpStatusCode.OK,
            $$"""{ "avisos": [ { "avisoId": "{{Guid.NewGuid()}}", "tipo": "estorno-talvez", "estornoId": "{{Guid.NewGuid()}}", "autorizacaoId": "{{Guid.NewGuid()}}", "origem": "emissor", "decididoEm": "2026-12-11T13:00:00Z" } ] }"""));

        Assert.IsType<BandeiraIndisponivel>(await cliente.ListarAvisosEstornoAsync(25, Ct));
    }

    [Theory]
    [InlineData(204, true)]
    [InlineData(404, false)]
    public async Task ConfirmarAvisoEstorno_204Confirmado(int status, bool confirmado)
    {
        var aviso = AvisoEstornoBandeiraId.De(Guid.NewGuid());
        var (cliente, handler) = Cliente((_, _) => new HttpResponseMessage((HttpStatusCode)status));

        var resposta = await cliente.ConfirmarAvisoEstornoAsync(aviso, Ct);

        Assert.Equal(confirmado, resposta is RecebimentoAvisoConfirmado);
        var requisicao = Assert.Single(handler.Recebidas).Requisicao;
        Assert.Equal(("POST", $"/v1/estornos/avisos/{aviso.Valor}/recebimento"), (requisicao.Method.Method, requisicao.RequestUri!.AbsolutePath));
    }

    [Fact]
    public async Task LiberarLimite_CorpoEChave_ELimiteNovo()
    {
        var (cartao, liberacao) = (CartaoBandeiraId.De(Guid.NewGuid()), Guid.NewGuid());
        var (cliente, handler) = Cliente((_, _) => HandlerFalso.Json(HttpStatusCode.OK,
            $$"""{ "liberacaoId": "{{liberacao}}", "repetida": true, "limite": {{Limite}} }"""));

        var resposta = await cliente.LiberarLimiteAsync(cartao, liberacao, 196.00m, Ct);

        Assert.Equal(new LimiteLiberadoNaBandeira(new LimiteInformado(2000m, 1700m, 2), Repetida: true), resposta);
        var (requisicao, corpo) = Assert.Single(handler.Recebidas);
        Assert.Equal(("POST", $"/v1/cartoes/{cartao.Valor}/liberacoes"), (requisicao.Method.Method, requisicao.RequestUri!.AbsolutePath));
        Assert.Equal(liberacao.ToString(), requisicao.Headers.GetValues("Idempotency-Key").Single());
        Assert.Contains("\"valor\":196.00", corpo, StringComparison.Ordinal);
        Assert.Contains($"\"liberacaoId\":\"{liberacao}\"", corpo, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(422, "urn:bandeira:problema:liberacao-acima-do-utilizado", true)]
    [InlineData(422, "urn:bandeira:problema:outro", false)]
    [InlineData(404, "urn:bandeira:problema:cartao-nao-encontrado", false)]
    public async Task LiberarLimite_AcimaDoUtilizadoRecusada_DemaisIndisponivel(int status, string tipo, bool recusada)
    {
        var (cliente, _) = Cliente((_, _) => HandlerFalso.Json((HttpStatusCode)status, $$"""{ "type": "{{tipo}}", "status": {{status}} }"""));

        var resposta = await cliente.LiberarLimiteAsync(CartaoBandeiraId.De(Guid.NewGuid()), Guid.NewGuid(), 10m, Ct);

        Assert.Equal(recusada, resposta is LiberacaoRecusadaPelaBandeira);
        Assert.Equal(!recusada, resposta is BandeiraIndisponivel);
    }
}

/// <summary>Opções do cliente (specs/025-bandeira-externa, R5, R7, R10; FR-031a; T030).</summary>
public class BandeiraOptionsTests
{
    private static BandeiraOptions Validas() => new() { Url = new Uri("https://bandeira:8443"), ChaveApi = "chave" };

    [Fact]
    public void Padroes_DoR5EDoR7()
    {
        var opcoes = Validas();

        Assert.Equal((TimeSpan.FromSeconds(4.5), TimeSpan.FromSeconds(2), 1, TimeSpan.FromMilliseconds(200)),
            (opcoes.TempoTotal, opcoes.TempoPorTentativa, opcoes.NovasTentativas, opcoes.EsperaNovaTentativa));
        Assert.Equal((0.5, TimeSpan.FromSeconds(30), 5, TimeSpan.FromSeconds(15)),
            (opcoes.CircuitoProporcaoFalhas, opcoes.CircuitoJanela, opcoes.CircuitoMinimoChamadas, opcoes.CircuitoPausa));
        Assert.Equal([5_000, 30_000, 120_000, 600_000, 1_800_000, .. Enumerable.Repeat(3_600_000, 19)], opcoes.Intervalos);
        Assert.Equal((TimeSpan.FromSeconds(30), 50), (opcoes.IntervaloRegistroPendentes, opcoes.LoteRegistroPendentes));
        Assert.True(new ValidadorBandeiraOptions().Validate(null, opcoes).Succeeded);
    }

    [Fact]
    public void Http_EhRejeitado_ESemUrlOuSemChave_Tambem()
    {
        var validador = new ValidadorBandeiraOptions();
        var http = Validas();
        http.Url = new Uri("http://bandeira:8443");
        var semChave = Validas();
        semChave.ChaveApi = " ";

        Assert.True(validador.Validate(null, http).Failed);
        Assert.True(validador.Validate(null, new BandeiraOptions { ChaveApi = "x" }).Failed);
        Assert.True(validador.Validate(null, semChave).Failed);
    }

    [Fact]
    public void CertificadoAc_SeInformado_PrecisaSerLegivel()
    {
        var opcoes = Validas();
        opcoes.CertificadoAc = Path.Combine(Path.GetTempPath(), $"nao-existe-{Guid.NewGuid():N}.crt");

        Assert.True(new ValidadorBandeiraOptions().Validate(null, opcoes).Failed);
    }
}

/// <summary>
/// Teste de contrato do lado do Bank (specs/025-bandeira-externa, FR-034, R13; T032): os pedidos que o
/// <see cref="ClienteBandeira"/> monta batem com cada <c>requisicao</c> dos exemplos compartilhados, e toda <c>resposta</c>
/// é lida sem perda.
/// </summary>
public sealed class ExemplosContratoBandeiraTests : IDisposable
{
    private static readonly string Pasta = Path.Combine(AppContext.BaseDirectory, "ExemplosBandeira");

    private readonly MetricasCapturadasBase _metricas = new(f => new MetricasCartoes(f));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _metricas.Dispose();

    public static TheoryData<string> Exemplos() => [.. Directory.GetFiles(Pasta, "*.json")
        .Select(arquivo => Path.GetFileNameWithoutExtension(arquivo))
        .Where(n => !n.StartsWith("consultar.", StringComparison.Ordinal) && !n.StartsWith("sem-chave.", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Exemplos))]
    public async Task PedidoEResposta_BatemComOExemplo(string nome)
    {
        var exemplo = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(Pasta, nome + ".json"), Ct))!;
        var requisicao = exemplo["requisicao"]!;
        var resposta = exemplo["resposta"]!;
        var (cartaoId, autorizacaoId) = (Guid.NewGuid(), Guid.NewGuid());
        var handler = new HandlerFalso((_, _) => HandlerFalso.Json((HttpStatusCode)resposta["status"]!.GetValue<int>(), Preencher(resposta["corpo"])));
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://bandeira.teste/") };
        var cliente = new ClienteBandeira(http, (MetricasCartoes)_metricas.Instancia, NullLogger<ClienteBandeira>.Instance);

        var corpo = requisicao["corpo"];
        var chave = requisicao["cabecalhos"]?["Idempotency-Key"]?.GetValue<string>();
        var resultado = nome.Split('.')[0] switch
        {
            "registrar" => await cliente.RegistrarAsync(new PedidoRegistroBandeira(
                Guid.Parse(chave!), NumeroCartao.Criar(corpo!["numero"]!.GetValue<string>()).Valor, corpo["rede"]!.GetValue<string>(),
                corpo["validade"]!.GetValue<string>(), corpo["limiteTotal"]!.GetValue<decimal>(), corpo["limiteUtilizado"]!.GetValue<decimal>(),
                [.. corpo["faturasEmAtraso"]!.AsArray().Select(f => Guid.Parse(f!.GetValue<string>()))]), Ct),
            "autorizar" => await cliente.AutorizarAsync(new PedidoAutorizacaoBandeira(
                Guid.Parse(chave!), NumeroCartao.Criar(corpo!["numero"]!.GetValue<string>()).Valor, corpo["validade"]!.GetValue<string>(),
                corpo["valor"]!.GetValue<decimal>(), corpo["estabelecimento"]!.GetValue<string>(), corpo["parcelas"]!.GetValue<int>()), Ct),
            "confirmar" => await cliente.ConfirmarAsync(AutorizacaoBandeiraId.De(autorizacaoId), Ct),
            "pagamento-fatura" => await cliente.InformarPagamentoFaturaAsync(
                CartaoBandeiraId.De(cartaoId), FaturaId.De(Guid.Parse(corpo!["faturaId"]!.GetValue<string>())), corpo["valor"]!.GetValue<decimal>(), Ct),
            "inadimplencia" => await cliente.InformarInadimplenciaAsync(
                CartaoBandeiraId.De(cartaoId), FaturaId.De(Guid.Parse(corpo!["faturaId"]!.GetValue<string>())), Ct),
            "estorno" => await cliente.SolicitarEstornoAsync(AutorizacaoBandeiraId.De(autorizacaoId), EstornoId.De(Guid.Parse(chave!)), Ct),
            "avisos-estorno" => await cliente.ListarAvisosEstornoAsync(50, Ct),
            "liberacao" => await cliente.LiberarLimiteAsync(
                CartaoBandeiraId.De(cartaoId), Guid.Parse(corpo!["liberacaoId"]!.GetValue<string>()), corpo["valor"]!.GetValue<decimal>(), Ct),
            _ => throw new InvalidOperationException(nome),
        };

        var (enviada, corpoEnviado) = Assert.Single(handler.Recebidas);
        var rota = requisicao["rota"]!.GetValue<string>().Replace("{cartaoId}", cartaoId.ToString(), StringComparison.Ordinal)
            .Replace("{autorizacaoId}", autorizacaoId.ToString(), StringComparison.Ordinal);
        var caminho = rota.Contains('?', StringComparison.Ordinal) ? enviada.RequestUri!.PathAndQuery : enviada.RequestUri!.AbsolutePath;
        Assert.Equal((requisicao["metodo"]!.GetValue<string>(), rota), (enviada.Method.Method, caminho));
        if (chave is not null)
        {
            Assert.Equal(chave, enviada.Headers.GetValues("Idempotency-Key").Single());
        }

        if (corpo is not null)
        {
            Assert.True(JsonNode.DeepEquals(Normalizar(corpo), Normalizar(JsonNode.Parse(corpoEnviado!))), $"{nome}: {corpoEnviado}");
        }

        var esperado = (int)resposta["status"]! is >= 200 and < 300;
        Assert.True(esperado ? resultado is not BandeiraIndisponivel : resultado is BandeiraIndisponivel or LiberacaoRecusadaPelaBandeira, $"{nome}: {resultado}");
    }

    /// <summary>Números como decimais (300.00 = 300), para comparar pelo valor.</summary>
    private static JsonNode? Normalizar(JsonNode? no) => no switch
    {
        JsonObject objeto => new JsonObject(objeto.Select(p => KeyValuePair.Create(p.Key, Normalizar(p.Value)))),
        JsonArray lista => new JsonArray([.. lista.Select(Normalizar)]),
        JsonValue valor when valor.GetValueKind() == JsonValueKind.Number => JsonValue.Create(valor.GetValue<decimal>() / 1.000000000000000000000000000m),
        _ => no?.DeepClone(),
    };

    /// <summary>Troca os marcadores da resposta do exemplo por valores do formato certo.</summary>
    private static string Preencher(JsonNode? corpo)
    {
        if (corpo is null)
        {
            return "{}";
        }

        var copia = corpo.DeepClone();
        Visitar(copia);
        return copia.ToJsonString();

        static void Visitar(JsonNode no)
        {
            if (no is JsonArray lista)
            {
                foreach (var item in lista.OfType<JsonNode>())
                {
                    Visitar(item);
                }

                return;
            }

            if (no is not JsonObject objeto)
            {
                return;
            }

            foreach (var (chave, valor) in objeto.ToList())
            {
                switch (valor)
                {
                    case JsonValue v when v.GetValueKind() == JsonValueKind.String && v.GetValue<string>() == "$ausente":
                        objeto.Remove(chave);
                        break;
                    case JsonValue v when v.GetValueKind() == JsonValueKind.String && v.GetValue<string>() is "$uuid":
                        objeto[chave] = Guid.NewGuid().ToString();
                        break;
                    case JsonValue v when v.GetValueKind() == JsonValueKind.String && v.GetValue<string>() is "$data-hora":
                        objeto[chave] = "2026-12-01T13:14:00Z";
                        break;
                    case JsonValue v when v.GetValueKind() == JsonValueKind.String && v.GetValue<string>() is "$codigo-autorizacao":
                        objeto[chave] = "A1B2C3";
                        break;
                    case JsonNode filho:
                        Visitar(filho);
                        break;
                }
            }
        }
    }
}

/// <summary>Contrato dos eventos de Cartões para a bandeira (specs/025-bandeira-externa, contracts/eventos-cartoes-bandeira.md; T051, T085).</summary>
public class ContratoEventosCartoesBandeiraTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);

    private static Cartao CartaoAtivo()
    {
        var cartao = Bank.UnitTests.Application.Cartoes.CartoesDeTeste.Cartao(2000m);
        return cartao;
    }

    [Fact]
    public void CompraRegistrada_V1_CamposDoContrato_SemDadoSensivel()
    {
        var cartao = CartaoAtivo();
        var reserva = AutorizacaoBandeiraId.De(Guid.NewGuid());

        var evento = CompraRegistradaV1.Criar(cartao, reserva, 300m, Agora);

        Assert.Equal(("cartoes.compra-registrada", 1), (evento.Tipo, evento.Versao));
        var corpo = JsonDocument.Parse(evento.Payload).RootElement;
        Assert.Equal(["eventoId", "cartaoId", "cartaoBandeiraId", "autorizacaoBandeiraId", "valor", "moeda", "ocorridoEm"], corpo.EnumerateObject().Select(p => p.Name));
        Assert.Equal((evento.Id.Valor, reserva.Valor, 300m, "BRL"),
            (corpo.GetProperty("eventoId").GetGuid(), corpo.GetProperty("autorizacaoBandeiraId").GetGuid(), corpo.GetProperty("valor").GetDecimal(), corpo.GetProperty("moeda").GetString()));
        Assert.DoesNotContain("numero", evento.Payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cvv", evento.Payload, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FaturaPagaEFaturaVencida_V1_CamposDoContrato()
    {
        var cartao = CartaoAtivo();
        var fatura = Bank.UnitTests.Application.Cartoes.CartoesDeTeste.Fatura(cartao);

        var paga = JsonDocument.Parse(FaturaPagaV1.Criar(cartao, fatura, 800m, Agora).Payload).RootElement;
        var vencida = JsonDocument.Parse(FaturaVencidaV1.Criar(cartao.CartaoBandeiraId!.Value, fatura, Agora).Payload).RootElement;

        Assert.Equal(["eventoId", "cartaoId", "cartaoBandeiraId", "faturaId", "competencia", "valorLiberado", "moeda", "ocorridoEm"], paga.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["eventoId", "cartaoId", "cartaoBandeiraId", "faturaId", "competencia", "vencimento", "ocorridoEm"], vencida.EnumerateObject().Select(p => p.Name));
        Assert.Equal("2026-12", paga.GetProperty("competencia").GetString());
        Assert.Equal(fatura.Vencimento.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), vencida.GetProperty("vencimento").GetString());
    }
}
