using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bank.IntegrationTests.Simulacao;

/// <summary>
/// Bandeira simulada em processo para os testes do Bank (specs/025-bandeira-externa, R13; T037): um
/// <see cref="HttpMessageHandler"/> com estado que segue o contrato v1 (registro com idempotência, autorização com reserva
/// dentro do limite, confirmação, pagamento de fatura e inadimplência; estornos, avisos de decisão e liberações de limite da
/// specs/027-pagamento-parcial-estorno). As decisões são serializadas por um bloqueio
/// único, como o <c>FOR UPDATE</c> da bandeira real. Modos programáveis simulam as falhas da US2.
/// </summary>
public sealed class BandeiraSimulada : HttpMessageHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Lock _trava = new();
    private readonly Dictionary<Guid, CartaoSimulado> _cartoes = [];
    private readonly Dictionary<Guid, Guid> _registros = [];
    private readonly Dictionary<Guid, JsonObject> _autorizacoesPorChave = [];
    private readonly Dictionary<Guid, AutorizacaoSimulada> _autorizacoes = [];
    private readonly Dictionary<Guid, EstornoSimulado> _estornos = [];
    private readonly Dictionary<Guid, Guid> _estornosPorChave = [];
    private readonly List<JsonObject> _avisos = [];
    private readonly Dictionary<Guid, decimal> _liberacoes = [];
    private int _falhasNaConfirmacao;

    public sealed class CartaoSimulado
    {
        public Guid Id { get; init; }

        public string Numero { get; init; } = string.Empty;

        public string Validade { get; init; } = string.Empty;

        public decimal Total { get; set; }

        public decimal Utilizado { get; set; }

        public long Versao { get; set; } = 1;

        public bool Bloqueado { get; set; }

        public HashSet<Guid> FaturasEmAtraso { get; } = [];

        public HashSet<Guid> FaturasPagas { get; } = [];

        public decimal Disponivel => Total - Utilizado;
    }

    public sealed record AutorizacaoSimulada(Guid Id, Guid CartaoId, decimal Valor)
    {
        public bool Confirmada { get; set; }
    }

    /// <summary>Estorno pedido pelo emissor ou iniciado pela bandeira (situação pendente, aprovado ou recusado).</summary>
    public sealed record EstornoSimulado(Guid Id, Guid AutorizacaoId, Guid? ChaveEmissor)
    {
        public string Situacao { get; set; } = "pendente";
    }

    /// <summary>Requisições recebidas, com cabeçalhos e corpo.</summary>
    public ConcurrentQueue<(HttpMethod Metodo, string Rota, Dictionary<string, string> Cabecalhos, string? Corpo)> Recebidas { get; } = new();

    /// <summary>Lança <see cref="HttpRequestException"/> (rede).</summary>
    public bool ForaDoAr { get; set; }

    /// <summary>Espera antes de responder (respeita o cancelamento do pipeline).</summary>
    public TimeSpan Atraso { get; set; }

    /// <summary>Responde só este status, sem efeito.</summary>
    public HttpStatusCode? StatusForcado { get; set; }

    /// <summary>
    /// Quantas das próximas confirmações respondem 503, sem efeito; depois a bandeira volta sozinha. Conta chamadas, não
    /// tempo: a falha acontece sempre, qualquer que seja a velocidade da máquina.
    /// </summary>
    public int FalhasNaConfirmacao
    {
        get => Volatile.Read(ref _falhasNaConfirmacao);
        set => Volatile.Write(ref _falhasNaConfirmacao, value);
    }

    public bool JsonInvalido { get; set; }

    /// <summary>Recusa toda autorização com este motivo.</summary>
    public string? MotivoForcado { get; set; }

    /// <summary>Aprova (e reserva) e só então espera: a resposta chega depois do tempo limite do Bank.</summary>
    public TimeSpan? AprovarDepoisDoTempo { get; set; }

    /// <summary>Registra e perde a resposta (falha de rede depois do efeito).</summary>
    public bool PerderRespostaDoRegistro { get; set; }

    public int Contar(string rotaContem, HttpMethod? metodo = null) =>
        Recebidas.Count(r => r.Rota.Contains(rotaContem, StringComparison.Ordinal) && (metodo is null || r.Metodo == metodo));

    public CartaoSimulado? CartaoPorNumero(string numero)
    {
        lock (_trava)
        {
            return _cartoes.Values.FirstOrDefault(c => c.Numero == numero);
        }
    }

    public CartaoSimulado? Cartao(Guid id)
    {
        lock (_trava)
        {
            return _cartoes.GetValueOrDefault(id);
        }
    }

    /// <summary>Confirma todas as reservas, como faria o Worker (para os testes só com a API).</summary>
    public void ConfirmarTodas()
    {
        lock (_trava)
        {
            foreach (var autorizacao in _autorizacoes.Values)
            {
                autorizacao.Confirmada = true;
            }
        }
    }

    /// <summary>O estorno pedido com a chave (id do estorno no Bank), se houver.</summary>
    public EstornoSimulado? EstornoDoEmissor(Guid estornoNoBank)
    {
        lock (_trava)
        {
            return _estornosPorChave.TryGetValue(estornoNoBank, out var id) ? _estornos[id] : null;
        }
    }

    /// <summary>Decisão do operador ou da rotina: muda a situação e gera o aviso para o emissor.</summary>
    public Guid Decidir(Guid estornoId, bool aprovado, string? motivo = null)
    {
        lock (_trava)
        {
            var estorno = _estornos[estornoId];
            estorno.Situacao = aprovado ? "aprovado" : "recusado";
            return Avisar(estorno, aprovado, aprovado ? null : motivo ?? "Recusado pelo emissor do cartão");
        }
    }

    /// <summary>Estorno aberto pelo portador direto na bandeira e já aprovado (sem pedido do emissor).</summary>
    public Guid EstornarPelaBandeira(Guid autorizacaoId)
    {
        lock (_trava)
        {
            var estorno = new EstornoSimulado(Guid.CreateVersion7(), autorizacaoId, null) { Situacao = "aprovado" };
            _estornos[estorno.Id] = estorno;
            Avisar(estorno, aprovado: true, motivo: null);
            return estorno.Id;
        }
    }

    public IReadOnlyList<EstornoSimulado> Estornos()
    {
        lock (_trava)
        {
            return [.. _estornos.Values];
        }
    }

    /// <summary>Avisos ainda não confirmados pelo emissor.</summary>
    public int AvisosPendentes()
    {
        lock (_trava)
        {
            return _avisos.Count;
        }
    }

    public IReadOnlyList<AutorizacaoSimulada> Autorizacoes()
    {
        lock (_trava)
        {
            return [.. _autorizacoes.Values];
        }
    }

    /// <summary>Volta ao normal (sem falhas programadas).</summary>
    public void Normalizar()
    {
        (ForaDoAr, Atraso, StatusForcado, JsonInvalido, MotivoForcado, AprovarDepoisDoTempo, PerderRespostaDoRegistro) =
            (false, TimeSpan.Zero, null, false, null, null, false);
        FalhasNaConfirmacao = 0;
    }

#pragma warning disable CA2215 // de propósito: o IHttpClientFactory recicla handlers, e esta simulada não pode perder o estado
    protected override void Dispose(bool disposing)
    {
    }
#pragma warning restore CA2215

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var corpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var cabecalhos = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        var rota = request.RequestUri!.AbsolutePath;
        Recebidas.Enqueue((request.Method, rota, cabecalhos, corpo));

        if (ForaDoAr)
        {
            throw new HttpRequestException("Bandeira simulada fora do ar.");
        }

        if (Atraso > TimeSpan.Zero)
        {
            await Task.Delay(Atraso, cancellationToken);
        }

        if (StatusForcado is { } status)
        {
            return Resposta(status, new JsonObject { ["type"] = "urn:bandeira:problema:forcado", ["status"] = (int)status });
        }

        if (JsonInvalido)
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{ isto não é json", Encoding.UTF8, "application/json") };
        }

        var chave = cabecalhos.TryGetValue("Idempotency-Key", out var texto) && Guid.TryParse(texto, out var c) ? c : Guid.Empty;
        var entrada = corpo is null ? null : JsonNode.Parse(corpo)?.AsObject();
        var segmentos = rota.Trim('/').Split('/');
        HttpResponseMessage resposta;
        TimeSpan? esperarDepois = null;
        lock (_trava)
        {
            resposta = (request.Method.Method, segmentos) switch
            {
                ("POST", ["v1", "cartoes"]) => Registrar(chave, entrada!),
                ("GET", ["v1", "cartoes", var id]) => _cartoes.TryGetValue(Guid.Parse(id), out var cartao)
                    ? Resposta(HttpStatusCode.OK, CartaoJson(cartao))
                    : Problema(HttpStatusCode.NotFound, "cartao-nao-encontrado"),
                ("POST", ["v1", "autorizacoes"]) => Autorizar(chave, entrada!, out esperarDepois),
                ("POST", ["v1", "autorizacoes", var id, "confirmacao"]) => Confirmar(Guid.Parse(id)),
                ("POST", ["v1", "cartoes", var id, "pagamentos-fatura"]) => PagarFatura(Guid.Parse(id), entrada!),
                ("POST", ["v1", "cartoes", var id, "inadimplencias"]) => Inadimplencia(Guid.Parse(id), entrada!),
                ("POST", ["v1", "autorizacoes", var id, "estornos"]) => SolicitarEstorno(Guid.Parse(id), chave),
                ("GET", ["v1", "estornos", "avisos"]) => ListarAvisos(request.RequestUri!.Query),
                ("POST", ["v1", "estornos", "avisos", var id, "recebimento"]) => ConfirmarAviso(Guid.Parse(id)),
                ("POST", ["v1", "cartoes", var id, "liberacoes"]) => Liberar(Guid.Parse(id), chave, entrada!),
                _ => Problema(HttpStatusCode.NotFound, "nao-encontrado"),
            };
        }

        if (esperarDepois is { } espera)
        {
            await Task.Delay(espera, cancellationToken);
        }

        if (PerderRespostaDoRegistro && rota.EndsWith("/v1/cartoes", StringComparison.Ordinal))
        {
            throw new HttpRequestException("Resposta do registro perdida.");
        }

        return resposta;
    }

    private HttpResponseMessage Registrar(Guid chave, JsonObject entrada)
    {
        if (_registros.TryGetValue(chave, out var existente))
        {
            return Resposta(HttpStatusCode.OK, CartaoJson(_cartoes[existente]));
        }

        var numero = entrada["numero"]!.GetValue<string>();
        if (_cartoes.Values.Any(c => c.Numero == numero))
        {
            return Problema(HttpStatusCode.Conflict, "numero-ja-registrado");
        }

        var cartao = new CartaoSimulado
        {
            Id = Guid.CreateVersion7(),
            Numero = numero,
            Validade = entrada["validade"]!.GetValue<string>(),
            Total = entrada["limiteTotal"]!.GetValue<decimal>(),
            Utilizado = entrada["limiteUtilizado"]?.GetValue<decimal>() ?? 0m,
        };
        foreach (var fatura in entrada["faturasEmAtraso"]?.AsArray() ?? [])
        {
            cartao.FaturasEmAtraso.Add(Guid.Parse(fatura!.GetValue<string>()));
        }

        _cartoes[cartao.Id] = cartao;
        _registros[chave] = cartao.Id;
        return Resposta(HttpStatusCode.Created, CartaoJson(cartao));
    }

    private HttpResponseMessage Autorizar(Guid chave, JsonObject entrada, out TimeSpan? esperarDepois)
    {
        esperarDepois = null;
        if (_autorizacoesPorChave.TryGetValue(chave, out var anterior))
        {
            esperarDepois = AprovarDepoisDoTempo; // lenta também na repetição da mesma chave
            return Resposta(HttpStatusCode.OK, (JsonObject)anterior.DeepClone());
        }

        var numero = entrada["numero"]!.GetValue<string>();
        var validade = entrada["validade"]!.GetValue<string>();
        var valor = entrada["valor"]!.GetValue<decimal>();
        var cartao = _cartoes.Values.FirstOrDefault(c => c.Numero == numero && c.Validade == validade);
        var id = Guid.CreateVersion7();
        JsonObject decisao;
        if (cartao is null)
        {
            decisao = new JsonObject { ["autorizacaoId"] = id, ["resultado"] = "recusada", ["motivo"] = "cartao-nao-registrado" };
        }
        else
        {
            var motivo = MotivoForcado
                ?? (cartao.Bloqueado ? "cartao-bloqueado"
                    : cartao.FaturasEmAtraso.Count > 0 ? "inadimplencia"
                    : valor > cartao.Disponivel ? "limite-insuficiente"
                    : null);
            if (motivo is null)
            {
                cartao.Utilizado += valor;
                cartao.Versao++;
                _autorizacoes[id] = new AutorizacaoSimulada(id, cartao.Id, valor);
                decisao = new JsonObject
                {
                    ["autorizacaoId"] = id,
                    ["resultado"] = "aprovada",
                    ["codigoAutorizacao"] = "S" + Random.Shared.Next(10_000, 99_999).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["reservadaAte"] = DateTimeOffset.UtcNow.AddMinutes(14).ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                    ["cartaoId"] = cartao.Id,
                    ["limite"] = LimiteJson(cartao),
                };
                esperarDepois = AprovarDepoisDoTempo;
            }
            else
            {
                decisao = new JsonObject
                {
                    ["autorizacaoId"] = id,
                    ["resultado"] = "recusada",
                    ["motivo"] = motivo,
                    ["cartaoId"] = cartao.Id,
                    ["limite"] = LimiteJson(cartao),
                };
            }
        }

        _autorizacoesPorChave[chave] = decisao;
        return Resposta(HttpStatusCode.OK, (JsonObject)decisao.DeepClone());
    }

    private HttpResponseMessage Confirmar(Guid id)
    {
        if (FalhasNaConfirmacao > 0)
        {
            FalhasNaConfirmacao--; // sob a trava de SendAsync
            return Problema(HttpStatusCode.ServiceUnavailable, "forcado");
        }

        if (!_autorizacoes.TryGetValue(id, out var autorizacao))
        {
            return Problema(HttpStatusCode.NotFound, "autorizacao-nao-encontrada");
        }

        autorizacao.Confirmada = true;
        var cartao = _cartoes[autorizacao.CartaoId];
        return Resposta(HttpStatusCode.OK, new JsonObject
        {
            ["autorizacaoId"] = id, ["estado"] = "confirmada", ["tardia"] = false, ["limite"] = LimiteJson(cartao),
        });
    }

    private HttpResponseMessage PagarFatura(Guid cartaoId, JsonObject entrada)
    {
        if (!_cartoes.TryGetValue(cartaoId, out var cartao))
        {
            return Problema(HttpStatusCode.NotFound, "cartao-nao-encontrado");
        }

        var fatura = Guid.Parse(entrada["faturaId"]!.GetValue<string>());
        var repetido = cartao.FaturasPagas.Contains(fatura);
        if (!repetido)
        {
            var valor = entrada["valor"]!.GetValue<decimal>();
            if (valor > cartao.Utilizado)
            {
                return Problema(HttpStatusCode.UnprocessableEntity, "liberacao-acima-do-utilizado");
            }

            cartao.Utilizado -= valor;
            cartao.Versao++;
            cartao.FaturasPagas.Add(fatura);
            cartao.FaturasEmAtraso.Remove(fatura);
        }

        return Resposta(HttpStatusCode.OK, new JsonObject
        {
            ["faturaId"] = fatura, ["repetido"] = repetido, ["inadimplente"] = cartao.FaturasEmAtraso.Count > 0, ["limite"] = LimiteJson(cartao),
        });
    }

    private HttpResponseMessage Inadimplencia(Guid cartaoId, JsonObject entrada)
    {
        if (!_cartoes.TryGetValue(cartaoId, out var cartao))
        {
            return Problema(HttpStatusCode.NotFound, "cartao-nao-encontrado");
        }

        var fatura = Guid.Parse(entrada["faturaId"]!.GetValue<string>());
        var efeito = cartao.FaturasPagas.Contains(fatura) ? "ignorada-fatura-paga"
            : cartao.FaturasEmAtraso.Add(fatura) ? "marcada"
            : "repetida";
        return Resposta(HttpStatusCode.OK, new JsonObject
        {
            ["faturaId"] = fatura, ["efeito"] = efeito, ["inadimplente"] = cartao.FaturasEmAtraso.Count > 0, ["limite"] = LimiteJson(cartao),
        });
    }

    private HttpResponseMessage SolicitarEstorno(Guid autorizacaoId, Guid chave)
    {
        if (!_autorizacoes.TryGetValue(autorizacaoId, out var autorizacao))
        {
            return Problema(HttpStatusCode.NotFound, "autorizacao-nao-encontrada");
        }

        if (!autorizacao.Confirmada)
        {
            return Problema(HttpStatusCode.UnprocessableEntity, "autorizacao-nao-confirmada");
        }

        if (!_estornosPorChave.TryGetValue(chave, out var id))
        {
            var novo = new EstornoSimulado(Guid.CreateVersion7(), autorizacaoId, chave);
            _estornos[novo.Id] = novo;
            _estornosPorChave[chave] = id = novo.Id;
        }

        var estorno = _estornos[id];
        return Resposta(HttpStatusCode.OK, new JsonObject { ["estornoId"] = estorno.Id, ["autorizacaoId"] = autorizacaoId, ["situacao"] = estorno.Situacao });
    }

    private Guid Avisar(EstornoSimulado estorno, bool aprovado, string? motivo)
    {
        var avisoId = Guid.CreateVersion7();
        _avisos.Add(new JsonObject
        {
            ["avisoId"] = avisoId,
            ["tipo"] = aprovado ? "estorno-aprovado" : "estorno-recusado",
            ["estornoId"] = estorno.Id,
            ["autorizacaoId"] = estorno.AutorizacaoId,
            ["origem"] = estorno.ChaveEmissor is null ? "portador" : "emissor",
            ["motivo"] = motivo,
            ["decididoEm"] = DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
        });
        return avisoId;
    }

    private HttpResponseMessage ListarAvisos(string query)
    {
        var limite = query.StartsWith("?limite=", StringComparison.Ordinal) && int.TryParse(query[8..], out var l) ? l : 50;
        return Resposta(HttpStatusCode.OK, new JsonObject { ["avisos"] = new JsonArray([.. _avisos.Take(limite).Select(a => (JsonNode)a.DeepClone())]) });
    }

    private HttpResponseMessage ConfirmarAviso(Guid avisoId)
    {
        _avisos.RemoveAll(a => a["avisoId"]!.GetValue<Guid>() == avisoId);
        return new HttpResponseMessage(HttpStatusCode.NoContent);
    }

    private HttpResponseMessage Liberar(Guid cartaoId, Guid chave, JsonObject entrada)
    {
        if (!_cartoes.TryGetValue(cartaoId, out var cartao))
        {
            return Problema(HttpStatusCode.NotFound, "cartao-nao-encontrado");
        }

        var repetida = _liberacoes.ContainsKey(chave);
        if (!repetida)
        {
            var valor = entrada["valor"]!.GetValue<decimal>();
            if (valor > cartao.Utilizado)
            {
                return Problema(HttpStatusCode.UnprocessableEntity, "liberacao-acima-do-utilizado");
            }

            cartao.Utilizado -= valor;
            cartao.Versao++;
            _liberacoes[chave] = valor;
        }

        return Resposta(HttpStatusCode.OK, new JsonObject { ["liberacaoId"] = chave, ["repetida"] = repetida, ["limite"] = LimiteJson(cartao) });
    }

    private static JsonObject CartaoJson(CartaoSimulado cartao) => new()
    {
        ["cartaoId"] = cartao.Id,
        ["rede"] = cartao.Numero[0] == '4' ? "visa" : "mastercard",
        ["ultimosDigitos"] = cartao.Numero[^4..],
        ["estado"] = cartao.Bloqueado ? "bloqueado" : "ativo",
        ["inadimplente"] = cartao.FaturasEmAtraso.Count > 0,
        ["limite"] = LimiteJson(cartao),
    };

    private static JsonObject LimiteJson(CartaoSimulado cartao) => new()
    {
        ["total"] = cartao.Total, ["disponivel"] = cartao.Disponivel, ["moeda"] = "BRL", ["versao"] = cartao.Versao,
    };

    private static HttpResponseMessage Problema(HttpStatusCode status, string codigo) =>
        Resposta(status, new JsonObject { ["type"] = "urn:bandeira:problema:" + codigo, ["status"] = (int)status });

    private static HttpResponseMessage Resposta(HttpStatusCode status, JsonObject corpo) => new(status)
    {
        Content = new StringContent(corpo.ToJsonString(Json), Encoding.UTF8, (int)status >= 400 ? "application/problem+json" : "application/json"),
    };
}
