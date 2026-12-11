using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel.Aplicacao;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>
/// Bandeira programável para os testes unitários (specs/025-bandeira-externa, T037): guarda os cartões registrados,
/// decide como o contrato (registrado → bloqueado → inadimplência → limite), reserva, confirma e aplica os avisos. Com
/// <see cref="Indisponivel"/>, toda operação devolve <see cref="BandeiraIndisponivel"/>.
/// </summary>
internal sealed class BandeiraFalsa : IBandeira
{
    public sealed class CartaoNaBandeira(CartaoBandeiraId id, string numero, decimal total, decimal utilizado)
    {
        public CartaoBandeiraId Id { get; } = id;

        public string Numero { get; } = numero;

        public decimal Total { get; set; } = total;

        public decimal Utilizado { get; set; } = utilizado;

        public long Versao { get; set; } = 1;

        public bool Inadimplente { get; set; }

        public bool Bloqueado { get; set; }

        public LimiteInformado Limite => new(Total, Total - Utilizado, Versao);
    }

    private readonly Dictionary<AutorizacaoBandeiraId, CartaoNaBandeira> _autorizacoes = [];

    /// <summary>Estornos pedidos: chave do Bank → id na bandeira (specs/027-pagamento-parcial-estorno).</summary>
    public Dictionary<EstornoId, EstornoBandeiraId> Estornos { get; } = [];

    /// <summary>Avisos de estorno ainda não confirmados.</summary>
    public List<AvisoEstornoDaBandeira> Avisos { get; } = [];

    public List<AvisoEstornoBandeiraId> AvisosConfirmados { get; } = [];

    /// <summary>Liberações aplicadas, por id (idempotentes).</summary>
    public Dictionary<Guid, decimal> Liberacoes { get; } = [];

    /// <summary>Resposta forçada no pedido de estorno.</summary>
    public RespostaBandeira? ForcarEstorno { get; set; }

    /// <summary>Acrescenta um aviso de decisão para a próxima busca.</summary>
    public AvisoEstornoDaBandeira Avisar(string tipo, AutorizacaoBandeiraId autorizacao, EstornoBandeiraId estorno, DateTimeOffset decididoEm, string? motivo = null)
    {
        var aviso = new AvisoEstornoDaBandeira(AvisoEstornoBandeiraId.De(Guid.NewGuid()), tipo, estorno, autorizacao, "emissor", motivo, decididoEm);
        Avisos.Add(aviso);
        return aviso;
    }

    public List<CartaoNaBandeira> Cartoes { get; } = [];

    /// <summary>Tudo o que a bandeira recebeu, na ordem.</summary>
    public List<object> Pedidos { get; } = [];

    public bool Indisponivel { get; set; }

    /// <summary>Resposta forçada na autorização (por exemplo, um código desconhecido ou outro cartão).</summary>
    public Func<PedidoAutorizacaoBandeira, RespostaBandeira>? ForcarAutorizacao { get; set; }

    public CartaoNaBandeira Registrar(string numero, decimal total, decimal utilizado = 0m)
    {
        var cartao = new CartaoNaBandeira(CartaoBandeiraId.De(Guid.NewGuid()), numero, total, utilizado);
        Cartoes.Add(cartao);
        return cartao;
    }

    public CartaoNaBandeira? Do(CartaoBandeiraId? id) => Cartoes.Find(c => c.Id == id);

    public Task<RespostaBandeira> RegistrarAsync(PedidoRegistroBandeira pedido, CancellationToken cancellationToken)
    {
        Pedidos.Add(pedido);
        if (Indisponivel)
        {
            return Responder(new BandeiraIndisponivel("teste"));
        }

        var cartao = Cartoes.Find(c => c.Numero == pedido.Numero.Valor)
            ?? Registrar(pedido.Numero.Valor, pedido.LimiteTotal, pedido.LimiteUtilizado);
        cartao.Inadimplente = pedido.FaturasEmAtraso.Count > 0;
        return Responder(new CartaoRegistradoNaBandeira(cartao.Id, cartao.Limite));
    }

    public Task<RespostaBandeira> AutorizarAsync(PedidoAutorizacaoBandeira pedido, CancellationToken cancellationToken)
    {
        Pedidos.Add(pedido);
        if (Indisponivel)
        {
            return Responder(new BandeiraIndisponivel("teste"));
        }

        if (ForcarAutorizacao is { } forcar)
        {
            return Responder(forcar(pedido));
        }

        var cartao = Cartoes.Find(c => c.Numero == pedido.Numero.Valor);
        if (cartao is null)
        {
            return Responder(new CompraRecusadaNaBandeira("cartao-nao-registrado", null, null));
        }

        var motivo = cartao.Bloqueado ? "cartao-bloqueado"
            : cartao.Inadimplente ? "inadimplencia"
            : pedido.Valor > cartao.Total - cartao.Utilizado ? "limite-insuficiente"
            : null;
        if (motivo is not null)
        {
            return Responder(new CompraRecusadaNaBandeira(motivo, cartao.Id, cartao.Limite));
        }

        cartao.Utilizado += pedido.Valor;
        cartao.Versao++;
        var autorizacao = AutorizacaoBandeiraId.De(Guid.NewGuid());
        _autorizacoes[autorizacao] = cartao;
        return Responder(new CompraAprovadaNaBandeira(autorizacao, "A1B2C3", cartao.Id, cartao.Limite));
    }

    public Task<RespostaBandeira> ConfirmarAsync(AutorizacaoBandeiraId autorizacao, CancellationToken cancellationToken)
    {
        Pedidos.Add(autorizacao);
        if (Indisponivel)
        {
            return Responder(new BandeiraIndisponivel("teste"));
        }

        var cartao = _autorizacoes.TryGetValue(autorizacao, out var c) ? c : Cartoes.FirstOrDefault();
        return Responder(cartao is null ? new BandeiraIndisponivel("http-404") : new ReservaConfirmadaNaBandeira(cartao.Limite, Tardia: false));
    }

    public Task<RespostaBandeira> InformarPagamentoFaturaAsync(CartaoBandeiraId cartao, FaturaId fatura, decimal valor, CancellationToken cancellationToken)
    {
        Pedidos.Add((cartao, fatura, valor));
        if (Indisponivel)
        {
            return Responder(new BandeiraIndisponivel("teste"));
        }

        var naBandeira = Do(cartao);
        if (naBandeira is null)
        {
            return Responder(new BandeiraIndisponivel("http-404"));
        }

        if (valor > naBandeira.Utilizado)
        {
            return Responder(new LiberacaoRecusadaPelaBandeira("liberacao-acima-do-utilizado"));
        }

        naBandeira.Utilizado -= valor;
        naBandeira.Versao++;
        naBandeira.Inadimplente = false;
        return Responder(new AvisoAplicadoNaBandeira(naBandeira.Limite, false));
    }

    public Task<RespostaBandeira> InformarInadimplenciaAsync(CartaoBandeiraId cartao, FaturaId fatura, CancellationToken cancellationToken)
    {
        Pedidos.Add((cartao, fatura));
        if (Indisponivel)
        {
            return Responder(new BandeiraIndisponivel("teste"));
        }

        var naBandeira = Do(cartao);
        if (naBandeira is null)
        {
            return Responder(new BandeiraIndisponivel("http-404"));
        }

        naBandeira.Inadimplente = true;
        return Responder(new AvisoAplicadoNaBandeira(naBandeira.Limite, true));
    }

    public Task<RespostaBandeira> SolicitarEstornoAsync(AutorizacaoBandeiraId autorizacao, EstornoId estorno, CancellationToken cancellationToken)
    {
        Pedidos.Add((autorizacao, estorno));
        if (Indisponivel)
        {
            return Responder(new BandeiraIndisponivel("teste"));
        }

        if (ForcarEstorno is { } forcada)
        {
            return Responder(forcada);
        }

        if (!Estornos.TryGetValue(estorno, out var id))
        {
            id = EstornoBandeiraId.De(Guid.NewGuid());
            Estornos[estorno] = id;
        }

        return Responder(new EstornoAceitoNaBandeira(id, "pendente"));
    }

    public Task<RespostaBandeira> ListarAvisosEstornoAsync(int limite, CancellationToken cancellationToken) =>
        Responder(Indisponivel ? new BandeiraIndisponivel("teste") : new AvisosEstornoNaBandeira([.. Avisos.Take(limite)]));

    public Task<RespostaBandeira> ConfirmarAvisoEstornoAsync(AvisoEstornoBandeiraId aviso, CancellationToken cancellationToken)
    {
        if (Indisponivel)
        {
            return Responder(new BandeiraIndisponivel("teste"));
        }

        Avisos.RemoveAll(a => a.AvisoId == aviso);
        AvisosConfirmados.Add(aviso);
        return Responder(new RecebimentoAvisoConfirmado());
    }

    public Task<RespostaBandeira> LiberarLimiteAsync(CartaoBandeiraId cartao, Guid liberacaoId, decimal valor, CancellationToken cancellationToken)
    {
        Pedidos.Add((cartao, liberacaoId, valor));
        if (Indisponivel)
        {
            return Responder(new BandeiraIndisponivel("teste"));
        }

        var naBandeira = Do(cartao);
        if (naBandeira is null)
        {
            return Responder(new BandeiraIndisponivel("http-404"));
        }

        if (Liberacoes.ContainsKey(liberacaoId))
        {
            return Responder(new LimiteLiberadoNaBandeira(naBandeira.Limite, Repetida: true));
        }

        if (valor > naBandeira.Utilizado)
        {
            return Responder(new LiberacaoRecusadaPelaBandeira("liberacao-acima-do-utilizado"));
        }

        Liberacoes[liberacaoId] = valor;
        naBandeira.Utilizado -= valor;
        naBandeira.Versao++;
        return Responder(new LimiteLiberadoNaBandeira(naBandeira.Limite, Repetida: false));
    }

    private static Task<RespostaBandeira> Responder(RespostaBandeira resposta) => Task.FromResult(resposta);
}

/// <summary>Saída de eventos que guarda o que foi gravado.</summary>
internal sealed class SaidaDeEventosFalsa : ISaidaDeEventos
{
    public List<EventoDeIntegracao> Eventos { get; } = [];

    public void Adicionar(EventoDeIntegracao evento) => Eventos.Add(evento);
}
