using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel;
using Bank.UnitTests.Application.Cartoes;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cobrancas;

/// <summary>
/// Pagamento com cartão (specs/014-cartao-credito-cobrancas, US3; FR-014 a FR-021; research R3, R6, R10, R11), com
/// Cartões pelo contrato (dublê de <see cref="IPagamentosCartoes"/>; specs/021-modulo-cartoes, FR-026). A decisão da
/// bandeira é testada em <see cref="PagamentosCartoesTests"/>.
/// </summary>
public sealed class PagarCobrancaTests : IDisposable
{
    private const string Numero = "4000001234567899";

    private readonly BancoCartoes _banco = new();
    private readonly PagamentosCartoesFalsos _cartoes = new();
    private readonly LoggerCapturado<PagarCobranca> _logger = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private static PagarCobrancaComando Comando(UsuarioId pagador, Cobranca cobranca, Guid? chave = null, string cvv = "123", int? parcelas = null) =>
        new(pagador, cobranca.Id.ToString(), (chave ?? Guid.NewGuid()).ToString(), "LUCAS", Numero, "11/31", cvv, parcelas);

    private Task<Resultado<CobrancaPagaComCartao>> PagarAsync(PagarCobrancaComando comando) =>
        new PagarCobranca(_banco, _banco, _cartoes, _banco, _banco, _banco.Calendario, _banco.Relogio, _logger).ExecutarAsync(comando, Ct);

    [Fact]
    public async Task Aprovado_GravaRecebivelEEvento_ENaoMexeEmSaldo()
    {
        var pj = _banco.CriarPj();
        var pf = _banco.CriarPf();
        var cobranca = _banco.CriarCobranca(pj);

        var resultado = (await PagarAsync(Comando(pf.Id, cobranca))).Valor;

        Assert.False(resultado.Replay);
        Assert.Equal((cobranca.Id, 299.90m, "001", "Cafeteria Ltda"), (resultado.Pagamento.CobrancaId, resultado.Pagamento.Valor, resultado.Pagamento.CodigoBandeira, resultado.Pagamento.LojistaNome));
        Assert.Equal((StatusCobranca.Paga, pf.Id, "7899"), (cobranca.Status, cobranca.PagadorUsuarioId, cobranca.UltimosDigitosCartao));
        Assert.Equal((5000m, 0m), (pf.Carteira.Saldo, pj.Carteira.Saldo));
        Assert.Equal(299.90m, Assert.Single(_banco.Recebiveis).ValorBruto);
        Assert.Equal((pf.Id, "7899", "Cafeteria Ltda"), (Assert.Single(_banco.Eventos).PagadorUsuarioId, _banco.Eventos[0].UltimosDigitosCartao, _banco.Eventos[0].LojistaNome));

        var pedido = Assert.Single(_cartoes.Pedidos);
        Assert.Equal((cobranca.Id.Valor, 299.90m, "Café", "Cafeteria Ltda"), (pedido.Cobranca.Valor, pedido.Valor, pedido.Descricao, pedido.Estabelecimento));
    }

    /// <summary>US1 (specs/026-parcelamento-compras): a quantidade vai no pedido e volta com o total.</summary>
    [Fact]
    public async Task Parcelado_RepassaAsParcelasEDevolveOTotal()
    {
        var pj = _banco.CriarPj();
        var cobranca = _banco.CriarCobranca(pj, 1000.00m);

        var resultado = (await PagarAsync(Comando(_banco.CriarPf().Id, cobranca, parcelas: 14))).Valor;

        Assert.Equal(14, Assert.Single(_cartoes.Pedidos).Parcelas);
        Assert.Equal((1000.00m, 14, 1040.00m), (resultado.Pagamento.Valor, resultado.Pagamento.Parcelas, resultado.Pagamento.Total));
        Assert.Equal(1000.00m, Assert.Single(_banco.Recebiveis).ValorBruto); // o lojista recebe o valor da cobrança
    }

    [Fact]
    public async Task SemParcelas_AVista()
    {
        var cobranca = _banco.CriarCobranca(_banco.CriarPj());

        var resultado = (await PagarAsync(Comando(_banco.CriarPf().Id, cobranca))).Valor;

        Assert.Equal((1, 299.90m), (Assert.Single(_cartoes.Pedidos).Parcelas, resultado.Pagamento.Total));
    }

    /// <summary>FR-005: o erro de parcelas vem junto com os do cartão, sem chamar a bandeira.</summary>
    [Fact]
    public async Task ParcelasInvalidas_AcumulaComOsDadosDoCartao_SemAutorizar()
    {
        var cobranca = _banco.CriarCobranca(_banco.CriarPj(), 50m);
        _cartoes.ErrosDeValidacao.Add(Erro.Validacao("cvv", "CVV inválido."));

        var resultado = await PagarAsync(Comando(_banco.CriarPf().Id, cobranca, parcelas: 2));

        Assert.Equal(["cvv", "parcelas"], resultado.Erros.Select(e => e.Campo));
        Assert.Empty(_cartoes.Pedidos);
        Assert.Equal(StatusCobranca.Pendente, cobranca.Status);
    }

    [Fact]
    public async Task Repeticao_ComOutraQuantidade_Divergente()
    {
        var cobranca = _banco.CriarCobranca(_banco.CriarPj(), 300.00m);
        var pf = _banco.CriarPf();
        var chave = Guid.NewGuid();
        await PagarAsync(Comando(pf.Id, cobranca, chave, parcelas: 3));

        var mesma = await PagarAsync(Comando(pf.Id, cobranca, chave, parcelas: 3));
        var outra = await PagarAsync(Comando(pf.Id, cobranca, chave, parcelas: 2));

        Assert.True(mesma.Valor.Replay);
        Assert.Equal((3, 300.00m), (mesma.Valor.Pagamento.Parcelas, mesma.Valor.Pagamento.Total));
        Assert.Equal(ErrosIdempotencia.Divergente, Assert.Single(outra.Erros));
        Assert.Single(_cartoes.Pedidos);
    }

    [Fact]
    public async Task Validacao_AcumulaTodosOsCampos()
    {
        _cartoes.ErrosDeValidacao.AddRange(
        [
            Erro.Validacao("nomeTitularCartao", "x"), Erro.Validacao("numeroCartao", "x"), Erro.Validacao("validade", "x"), Erro.Validacao("cvv", "x"),
        ]);

        var resultado = await PagarAsync(new PagarCobrancaComando(_banco.CriarPf().Id, "x", null, " ", "1", "99", "1"));

        Assert.Equal([Entradas.CampoChave, "cobrancaId", "nomeTitularCartao", "numeroCartao", "validade", "cvv"], resultado.Erros.Select(e => e.Campo));
        Assert.Empty(_cartoes.Pedidos);
    }

    [Fact]
    public async Task Recusa_MantemPendente_ComMotivoEInstanteDaDecisao()
    {
        var cobranca = _banco.CriarCobranca(_banco.CriarPj());
        var em = CartoesDeTeste.Agora.AddMinutes(1);
        _cartoes.Proxima = PagamentosCartoesFalsos.Recusa(MotivoRecusa.LimiteInsuficiente, em);

        Assert.Equal(ErrosCartoes.LimiteInsuficiente, Assert.Single((await PagarAsync(Comando(_banco.CriarPf().Id, cobranca))).Erros));

        Assert.Equal((StatusCobranca.Pendente, MotivoRecusa.LimiteInsuficiente, em), (cobranca.Status, cobranca.UltimaRecusaMotivo, cobranca.UltimaRecusaEm));
        Assert.Empty(_banco.Recebiveis);
        Assert.Empty(_banco.Eventos);
    }

    [Fact]
    public async Task Inexistente_404_ENaoPendente_409()
    {
        var pf = _banco.CriarPf();
        var cancelada = _banco.CriarCobranca(_banco.CriarPj());
        cancelada.Cancelar(CartoesDeTeste.Agora, CartoesDeTeste.Hoje, "Cafeteria Ltda");

        Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await PagarAsync(Comando(pf.Id, cancelada) with { CobrancaId = Guid.NewGuid().ToString() })).Erros));
        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single((await PagarAsync(Comando(pf.Id, cancelada))).Erros));
        Assert.Empty(_cartoes.Pedidos);
        Assert.Equal(2, _banco.Desfeitas);
    }

    [Fact]
    public async Task MesmaChave_Replay_EDivergencias()
    {
        var pj = _banco.CriarPj();
        var pf = _banco.CriarPf();
        var (cobranca, outra) = (_banco.CriarCobranca(pj), _banco.CriarCobranca(pj));
        var chave = Guid.NewGuid();
        var primeiro = (await PagarAsync(Comando(pf.Id, cobranca, chave))).Valor;

        var repetido = (await PagarAsync(Comando(pf.Id, cobranca, chave))).Valor;

        Assert.True(repetido.Replay);
        Assert.Equal(primeiro.Pagamento, repetido.Pagamento);
        Assert.Equal(ErrosIdempotencia.Divergente, Assert.Single((await PagarAsync(Comando(pf.Id, outra, chave))).Erros));
        Assert.Equal(ErrosIdempotencia.Divergente, Assert.Single((await PagarAsync(Comando(pf.Id, cobranca, chave, cvv: "999"))).Erros));
        Assert.Single(_cartoes.Pedidos);
    }

    [Fact]
    public async Task RecusaNaoConsomeAChave()
    {
        var pf = _banco.CriarPf();
        var cobranca = _banco.CriarCobranca(_banco.CriarPj());
        var chave = Guid.NewGuid();
        _cartoes.Proxima = PagamentosCartoesFalsos.Recusa(MotivoRecusa.CartaoNaoAutorizado, CartoesDeTeste.Agora);
        await PagarAsync(Comando(pf.Id, cobranca, chave, cvv: "999"));

        Assert.True((await PagarAsync(Comando(pf.Id, cobranca, chave))).Sucesso);
    }

    [Fact]
    public async Task OutraRequisicaoComAMesmaChave_VistaDepoisDoBloqueio_OuNaConfirmacao()
    {
        var pj = _banco.CriarPj();
        var pf = _banco.CriarPf();
        var (a, b) = (_banco.CriarCobranca(pj, 1m), _banco.CriarCobranca(pj, 1m));
        var (chaveA, chaveB) = (Guid.NewGuid(), Guid.NewGuid());

        _banco.AoBloquear = () =>
        {
            _banco.AoBloquear = null;
            _cartoes.Aprovados[chaveA] = PagamentosCartoesFalsos.Aprovado(a, chaveA);
        };
        Assert.True((await PagarAsync(Comando(pf.Id, a, chaveA))).Valor.Replay);

        _banco.Confirmacoes.Enqueue(ResultadoGravacao.ChaveDuplicada);
        _cartoes.RegistrarAprovados = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => PagarAsync(Comando(pf.Id, b, chaveB)));
    }

    [Fact]
    public async Task NadaVazaNoTextoDoComandoNemNosLogs()
    {
        var pf = _banco.CriarPf();
        var cobranca = _banco.CriarCobranca(_banco.CriarPj());
        var comando = Comando(pf.Id, cobranca);
        _cartoes.Proxima = PagamentosCartoesFalsos.Recusa(MotivoRecusa.CartaoNaoAutorizado, CartoesDeTeste.Agora);
        await PagarAsync(comando with { Cvv = "987" });
        await PagarAsync(comando);

        Assert.DoesNotContain(Numero, comando.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Cvv", comando.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, _logger.Registros.Count);
        Assert.All(_logger.Registros, r =>
        {
            Assert.DoesNotContain(Numero, r.Mensagem, StringComparison.Ordinal);
            Assert.DoesNotContain(r.Propriedades.Values, v => Equals(v, "987") || Equals(v, Numero));
        });
    }

    [Fact]
    public async Task FalhaInesperada_Desfaz()
    {
        var cobranca = _banco.CriarCobranca(_banco.CriarPj());
        _cartoes.Falhar = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => PagarAsync(Comando(_banco.CriarPf().Id, cobranca)));

        Assert.Equal(1, _banco.Desfeitas);
        Assert.Equal(StatusCobranca.Pendente, cobranca.Status);
    }
}

/// <summary>
/// Dublê do contrato de Cartões: aprova por padrão (bandeira 001, final 7899), guarda o pagamento aprovado pela chave
/// e considera os dados conferidos quando o CVV não é 999.
/// </summary>
internal sealed class PagamentosCartoesFalsos : IPagamentosCartoes
{
    public List<Erro> ErrosDeValidacao { get; } = [];

    public List<PedidoAutorizacao> Pedidos { get; } = [];

    /// <summary>Pedidos da aprovação com o cartão do titular (specs/028-notificacoes-clientes, R7).</summary>
    public List<PedidoAutorizacaoTitular> PedidosTitular { get; } = [];

    public Dictionary<Guid, PagamentoAprovadoCartao> Aprovados { get; } = [];

    /// <summary>Próxima decisão; nula aprova.</summary>
    public DecisaoBandeira? Proxima { get; set; }

    public bool RegistrarAprovados { get; set; } = true;

    public bool Falhar { get; set; }

    public static DecisaoBandeira Recusa(MotivoRecusa motivo, DateTimeOffset em) =>
        new(ResultadoDecisao.Recusada, motivo, "001", "7899", null, null, CartoesDeTeste.Hoje, em, 1, 299.90m);

    public static PagamentoAprovadoCartao Aprovado(Cobranca cobranca, Guid chave) =>
        new(ReferenciaCobranca.De(cobranca.Id.Valor), cobranca.Valor, "001", "7899", "ABC" + chave.ToString("N")[..3].ToUpperInvariant(), "Cafeteria Ltda", CartoesDeTeste.Agora, true, 1, cobranca.Valor);

    public Resultado<DadosCartaoInformados> ValidarDados(string? nomeTitular, string? numero, string? validade, string? cvv) =>
        ErrosDeValidacao.Count > 0
            ? Resultado.Falha<DadosCartaoInformados>(ErrosDeValidacao)
            : Resultado.Ok(new DadosCartaoInformados(numero ?? string.Empty, validade ?? string.Empty, cvv ?? string.Empty));

    /// <summary>A regra real do Domain de Cartões (specs/026-parcelamento-compras, R3).</summary>
    public Resultado<int> ValidarParcelas(decimal valor, int? parcelas)
    {
        var plano = Bank.Modulos.Cartoes.Domain.PlanoParcelamento.Criar(valor, parcelas ?? 1);
        return plano.Sucesso ? Resultado.Ok(plano.Valor.Parcelas) : Resultado.Falha<int>(plano.Erros);
    }

    public Task<PagamentoAprovadoCartao?> ObterAprovadoPorChaveAsync(UsuarioId pagador, Guid chaveIdempotencia, DadosCartaoInformados dados, CancellationToken cancellationToken) =>
        Task.FromResult(Aprovados.TryGetValue(chaveIdempotencia, out var aprovado) ? aprovado with { DadosConferem = dados.Cvv != "999" } : null);

    public Task<DecisaoBandeira> AutorizarAsync(PedidoAutorizacao pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (!Falhar)
        {
            Pedidos.Add(pedido);
        }

        return Decidir(pedido.Cobranca, pedido.Valor, pedido.Parcelas, pedido.Estabelecimento, pedido.ChaveIdempotencia);
    }

    public Task<PagamentoAprovadoCartao?> ObterAprovadoDoTitularPorChaveAsync(UsuarioId pagador, Guid chaveIdempotencia, CancellationToken cancellationToken) =>
        Task.FromResult(Aprovados.TryGetValue(chaveIdempotencia, out var aprovado) ? aprovado : null);

    public Task<DecisaoBandeira> AutorizarComCartaoDoTitularAsync(PedidoAutorizacaoTitular pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        PedidosTitular.Add(pedido);
        return Decidir(pedido.Cobranca, pedido.Valor, pedido.Parcelas, pedido.Estabelecimento, pedido.ChaveIdempotencia);
    }

    private Task<DecisaoBandeira> Decidir(ReferenciaCobranca cobranca, decimal valor, int parcelas, string estabelecimento, Guid chave)
    {
        if (Falhar)
        {
            throw new InvalidOperationException("Falha de teste.");
        }

        var plano = Bank.Modulos.Cartoes.Domain.PlanoParcelamento.Criar(valor, parcelas).Valor;
        var decisao = Proxima ?? new DecisaoBandeira(
            ResultadoDecisao.Aprovada, null, "001", "7899", "ABC123", Guid.NewGuid(), CartoesDeTeste.Hoje, CartoesDeTeste.Agora, plano.Parcelas, plano.Total);
        Proxima = null;
        if (decisao.Resultado == ResultadoDecisao.Aprovada && RegistrarAprovados)
        {
            Aprovados[chave] = new PagamentoAprovadoCartao(
                cobranca, valor, decisao.CodigoBandeira!, decisao.UltimosDigitos, decisao.CodigoAutorizacao!, estabelecimento, decisao.Em, true, plano.Parcelas, plano.Total);
        }

        return Task.FromResult(decisao);
    }
}
