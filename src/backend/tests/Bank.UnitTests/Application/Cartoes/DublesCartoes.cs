using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Estornos;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Application.Faturas;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Application.Processamento;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.Modulos.Cobrancas.Application.Recebiveis;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Contas.Application.Abstracoes;
using Bank.Modulos.Contas.Application.Movimentacoes;
using Bank.Modulos.Contas.Application.Observabilidade;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.Modulos.Transferencias.Application.Transferencias;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>Relógio que os testes avançam.</summary>
internal sealed class RelogioDeTeste(DateTimeOffset agora) : TimeProvider
{
    public DateTimeOffset Agora { get; set; } = agora;

    public override DateTimeOffset GetUtcNow() => Agora;
}

/// <summary>Deriva dados previsíveis: o número vem do identificador e da variação; o CVV é sempre 123.</summary>
internal sealed class DadosCartaoFalsos : IDadosCartao
{
    public const string CvvPadrao = "123";

    public DadosDerivados Derivar(CartaoId cartaoId, Bandeira bandeira, int variacao, ValidadeCartao validade)
    {
        var numero = NumeroCartao.DePrefixo((bandeira.Codigo == Bandeira.CodigoVisa ? "40000" : "55555") + $"{variacao}{Math.Abs(cartaoId.GetHashCode()) % 1_000_000_000:D9}");
        return new DadosDerivados(numero, Cvv.Criar(CvvPadrao).Valor, "impressao-" + variacao + cartaoId);
    }

    public DadosDerivados Recuperar(Cartao cartao) => Derivar(cartao.Id, Bandeira.DeCodigo(cartao.CodigoBandeira)!, cartao.Variacao, cartao.Validade);

    public bool Conferem(Cartao cartao, NumeroCartao numero, ValidadeCartao validade, Cvv cvv)
    {
        var dados = Recuperar(cartao);
        return dados.Numero.Valor == numero.Valor && cartao.Validade == validade && dados.Cvv.Valor == cvv.Valor;
    }
}

/// <summary>
/// Banco em memória para os casos de uso da spec 014. Desfazer não reverte objetos já alterados (os testes
/// verificam o que foi gravado em <see cref="ConfirmarAsync"/>); a atomicidade real é dos testes de integração.
/// </summary>
internal sealed class BancoCartoes : IConsultasIdentidade, IConsultasContas, ICartaoRepositorio, ICobrancaRepositorio, ICobrancaConsultas, IFaturaRepositorio,
    IFaturaConsultas, IRecebivelRepositorio, IRecebivelConsultas, ICarteiraRepositorio, IUnidadeDeCobrancas, IUnidadeDeCartoes, IEstornoRepositorio, IDisposable
{
    private readonly List<Action> _pendentes = [];
    private readonly List<Fatura> _novas = []; // abertas nesta unidade de trabalho, como o Local do EF
    private bool _emTransacao;

    private readonly MetricasCapturadasBase _metricasCartoes = new(f => new MetricasCartoes(f));
    private readonly MetricasCapturadasBase _metricasCobrancas = new(f => new MetricasCobrancas(f));
    private readonly MetricasCapturadasBase _metricasProcessamento = new(f => new MetricasProcessamentoRecebiveis(f));
    private readonly MetricasCapturadasBase _metricasProcessamentoCartoes = new(f => new MetricasProcessamentoCartoes(f));
    private readonly MetricasCapturadasBase _metricasContas = new(f => new MetricasContas(f));

    public RelogioDeTeste Relogio { get; } = new(CartoesDeTeste.Agora);

    public CalendarioBrasilia Calendario { get; } = new();

    public DadosCartaoFalsos Dados { get; } = new();

    public CartoesOptions Opcoes { get; } = new();

    public List<UsuarioComCarteira> Usuarios { get; } = [];

    public List<Cartao> Cartoes { get; } = [];

    public List<Cobranca> Cobrancas { get; } = [];

    public List<AutorizacaoCartao> Autorizacoes { get; } = [];

    public List<CompraCartao> Compras { get; } = [];

    public List<CobrancaPaga> Eventos { get; } = [];

    public List<Fatura> Faturas { get; } = [];

    public List<LancamentoFatura> LancamentosFatura { get; } = [];

    public List<Recebivel> Recebiveis { get; } = [];

    public List<Lancamento> Lancamentos { get; } = [];

    /// <summary>Estornos de compra (specs/027-pagamento-parcial-estorno, data-model §1).</summary>
    public List<Estorno> Estornos { get; } = [];

    public List<AvisoEstorno> AvisosEstorno { get; } = [];

    /// <summary>Efeito do estorno no cobrador (data-model §2).</summary>
    public List<EstornoCobranca> EstornosCobranca { get; } = [];

    /// <summary>Dívidas de carteira (specs/027-pagamento-parcial-estorno, R9).</summary>
    public List<Divida> Dividas { get; } = [];

    public List<PagamentoDivida> PagamentosDivida { get; } = [];

    /// <summary>Dívidas incluídas na unidade de trabalho e ainda não confirmadas.</summary>
    private readonly List<Divida> _dividasNovas = [];

    /// <summary>Resultado das próximas confirmações, em ordem (simula restrições únicas).</summary>
    public Queue<ResultadoGravacao> Confirmacoes { get; } = new();

    /// <summary>Resultado das próximas confirmações dos casos de uso de Cartões (specs/021-modulo-cartoes, research R12).</summary>
    public Queue<ResultadoGravacaoCartoes> ConfirmacoesCartoes { get; } = new();

    /// <summary>Executado quando uma entidade é bloqueada (simula outra requisição).</summary>
    public Action? AoBloquear { get; set; }

    /// <summary>Falha ao bloquear o item com este identificador.</summary>
    public Guid? FalharAoBloquear { get; set; }

    public int Desfeitas { get; private set; }

    public MetricasCartoes MetricasCartoes => (MetricasCartoes)_metricasCartoes.Instancia;

    public MetricasCobrancas MetricasCobrancas => (MetricasCobrancas)_metricasCobrancas.Instancia;

    public MetricasProcessamentoRecebiveis MetricasProcessamentoRecebiveis => (MetricasProcessamentoRecebiveis)_metricasProcessamento.Instancia;

    public MetricasProcessamentoCartoes MetricasProcessamentoCartoes => (MetricasProcessamentoCartoes)_metricasProcessamentoCartoes.Instancia;

    public IEnumerable<(string Nome, double Valor, Dictionary<string, string?> Tags)> Medicoes =>
        [.. _metricasCartoes.Medicoes, .. _metricasCobrancas.Medicoes, .. _metricasProcessamento.Medicoes, .. _metricasProcessamentoCartoes.Medicoes,
            .. _metricasContas.Medicoes];

    public void Dispose()
    {
        _metricasCartoes.Dispose();
        _metricasCobrancas.Dispose();
        _metricasProcessamento.Dispose();
        _metricasProcessamentoCartoes.Dispose();
        _metricasContas.Dispose();
    }

    public UsuarioComCarteira CriarPf(decimal saldo = 5000m, string documento = "52998224725") => Criar("Lucas Silva", documento, TipoConta.PessoaFisica, saldo);

    public UsuarioComCarteira CriarPj() => Criar("Cafeteria Ltda", "12ABC34501DE35", TipoConta.PessoaJuridica, 0m);

    /// <summary>PF com cartão já emitido e, por padrão, registrado na bandeira falsa.</summary>
    public (UsuarioComCarteira Pf, Cartao Cartao, DadosDerivados Dados) CriarPfComCartao(decimal limite = 5000m, decimal saldo = 5000m, bool ativo = true, string documento = "52998224725")
    {
        var pf = CriarPf(saldo, documento);
        var id = CartaoId.Novo(Relogio.Agora);
        var validade = ValidadeCartao.DaEmissao(CartoesDeTeste.Hoje);
        var dados = Dados.Derivar(id, Bandeira.Visa, 0, validade);
        var cartao = Cartao.Emitir(id, pf.Id, Bandeira.Visa, pf.NomeCompleto, validade, 0, dados.Numero.UltimosDigitos, dados.ImpressaoDigital, limite, Relogio.Agora);
        if (ativo)
        {
            var naBandeira = BandeiraExterna.Registrar(dados.Numero.Valor, limite);
            cartao.Ativar(naBandeira.Id, naBandeira.Limite, Relogio.Agora);
        }

        Cartoes.Add(cartao);
        return (pf, cartao, dados);
    }

    public Cobranca CriarCobranca(UsuarioComCarteira lojista, decimal valor = 299.90m, UsuarioId? destinatario = null)
    {
        var cobranca = Cobranca.Emitir(lojista.Id, lojista.Carteira.Id, ValorMonetario.Criar(valor).Valor, "Café", CodigoCobranca.Novo(), Relogio.Agora, Calendario.Hoje(Relogio.Agora).Data, lojista.NomeCompleto, destinatario);
        Cobrancas.Add(cobranca);
        return cobranca;
    }

    /// <summary>Compra à vista aprovada no dia do relógio, com a fatura do ciclo e ainda sem lançamento (como as legadas, anteriores à spec 026).</summary>
    public PagamentoComCartao Comprar(Cartao cartao, UsuarioComCarteira lojista, decimal valor)
    {
        var hoje = Calendario.Hoje(Relogio.Agora).Data;
        var fatura = ObterOuAbrirNaoPagaAsync(cartao.Id, CompetenciaFatura.De(hoje), Relogio.Agora, default).Result;
        if (!Faturas.Contains(fatura))
        {
            Faturas.Add(fatura);
        }

        var execucao = PagamentoComCartao.Executar(CriarCobranca(lojista, valor), cartao, fatura, lojista.NomeCompleto, hoje, Guid.NewGuid(), Relogio.Agora).Valor;
        Autorizacoes.Add(execucao.Autorizacao);
        Compras.Add(execucao.Compra);
        Recebiveis.Add(execucao.Recebivel);
        Eventos.Add(execucao.Evento);
        _pendentes.Clear();
        _novas.Clear();
        _dividasNovas.Clear();
        _lancamentosNovos.Clear();
        _efeitosNovos.Clear();
        return execucao;
    }

    /// <summary>Implementação do contrato de Cartões sobre este banco (specs/021-modulo-cartoes, research R4 a R6).</summary>
    public PagamentosCartoes PagamentosCartoes() =>
        new(this, this, Dados, BandeiraExterna, Saida, Calendario, Relogio, MetricasCartoes, new LoggerCapturado<PagamentosCartoes>());

    /// <summary>Bandeira externa falsa (specs/025-bandeira-externa).</summary>
    public BandeiraFalsa BandeiraExterna { get; } = new();

    /// <summary>Eventos de Cartões gravados pela saída de eventos.</summary>
    public SaidaDeEventosFalsa Saida { get; } = new();

    public List<RegistroInicialBandeira> RegistrosIniciais { get; } = [];

    public RegistroNaBandeira RegistroNaBandeira() =>
        new(this, this, Dados, BandeiraExterna, this, Calendario, Relogio, new LoggerCapturado<RegistroNaBandeira>());

    public SolicitarCartao SolicitarCartao() =>
        new(this, this, Dados, this, RegistroNaBandeira(), new MonitorDeOpcoes<CartoesOptions>(Opcoes), Calendario, Relogio, MetricasCartoes, new LoggerCapturado<SolicitarCartao>());

    public RegistrarCartoesPendentes RegistrarCartoesPendentes() => new(this, RegistroNaBandeira());

    public AvisosBandeira AvisosBandeira(LoggerCapturado<AvisosBandeira>? logger = null) =>
        new(BandeiraExterna, this, this, Relogio, logger ?? new LoggerCapturado<AvisosBandeira>());

    /// <summary>Contrato de estorno de Cartões sobre este banco (specs/027-pagamento-parcial-estorno).</summary>
    public EstornosCartoes EstornosCartoes() =>
        new(this, this, Saida, new MonitorDeOpcoes<CartoesOptions>(Opcoes), Calendario, Relogio, MetricasCartoes, new LoggerCapturado<EstornosCartoes>());

    public LiberacaoDeLimite LiberacaoDeLimite() => new(this, Saida);

    public ApuracaoNoFechamento ApuracaoNoFechamento() => new(this, LiberacaoDeLimite());

    /// <summary>Reação real de Cobranças (uma instância por escopo, como no contêiner).</summary>
    public ReacaoEstorno ReacaoEstorno() => new(this, this, Movimentacao, Relogio, new LoggerCapturado<ReacaoEstorno>());

    public ReceberAvisoEstorno ReceberAvisoEstorno(IReacaoEstorno? reacao = null) =>
        new(this, this, this, reacao ?? ReacaoEstorno(), LiberacaoDeLimite(), this, Calendario, Relogio, MetricasCartoes, new LoggerCapturado<ReceberAvisoEstorno>());

    public ExpirarEstornos ExpirarEstornos(IReacaoEstorno? reacao = null) =>
        new(this, this, reacao ?? ReacaoEstorno(), this, new MonitorDeOpcoes<CartoesOptions>(Opcoes), Relogio, MetricasCartoes, new LoggerCapturado<ExpirarEstornos>());

    public InformacoesEstorno InformacoesEstorno() => new(EstornosCartoes(), this);

    public SolicitarEstorno SolicitarEstorno() =>
        new(this, this, this, EstornosCartoes(), Movimentacao, Bandeiras, InformacoesEstorno(), this, Relogio, MetricasCobrancas, new LoggerCapturado<SolicitarEstorno>());

    /// <summary>
    /// Paga a cobrança com o cartão pelo caminho real (autorização na bandeira falsa, compra, parcelas lançadas, recebível)
    /// e devolve a compra.
    /// </summary>
    public async Task<CompraCartao> PagarComCartaoAsync(UsuarioComCarteira pf, Cartao cartao, DadosDerivados dados, Cobranca cobranca, int parcelas = 1)
    {
        var resultado = await PagarCobranca().ExecutarAsync(
            new PagarCobrancaComando(pf.Id, cobranca.Id.Valor.ToString(), Guid.NewGuid().ToString(), "LUCAS SILVA", dados.Numero.Valor, cartao.Validade.ToString(), dados.Cvv.Valor, parcelas),
            default);
        Assert.True(resultado.Sucesso, string.Join("; ", resultado.Erros.Select(e => e.Codigo)));
        return Compras.Single(c => c.CobrancaId == ReferenciaCobranca.De(cobranca.Id.Valor));
    }

    public Task<Cartao?> ObterAsync(CartaoId cartaoId, CancellationToken cancellationToken) => Task.FromResult(Cartoes.Find(c => c.Id == cartaoId));

    public Task<RegistroInicialBandeira?> ObterRegistroInicialAsync(CartaoId cartaoId, CancellationToken cancellationToken) =>
        Task.FromResult(RegistrosIniciais.Find(r => r.CartaoId == cartaoId));

    public void Remover(RegistroInicialBandeira registro) => _pendentes.Add(() => RegistrosIniciais.Remove(registro));

    public Task<IReadOnlyList<CartaoId>> ListarPendentesAsync(int lote, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CartaoId>>([.. Cartoes.Where(c => c.Estado == EstadoCartao.PendenteRegistro).OrderBy(c => c.CriadoEm).Take(lote).Select(c => c.Id)]);

    public Task<IReadOnlyList<Fatura>> ListarVencidasNaoPagasAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Fatura>>([.. Faturas.Where(f => f.CartaoId == cartaoId && f.LiberadaEm != null && f.PagaEm == null && f.Vencimento < hoje)]);

    public Task<IReadOnlyList<CartaoId>> ListarCartoesComInadimplenciaAAvisarAsync(DateOnly hoje, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CartaoId>>([.. Faturas
            .Where(f => f.LiberadaEm != null && f.PagaEm == null && f.InadimplenciaAvisadaEm == null && f.Vencimento < hoje
                && Cartoes.Exists(c => c.Id == f.CartaoId && c.Estado == EstadoCartao.Ativo))
            .Select(f => f.CartaoId).Distinct()]);

    public Task<IReadOnlyList<Fatura>> ListarInadimplenciasAAvisarAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Fatura>>([.. Faturas.Where(f => f.CartaoId == cartaoId && f.LiberadaEm != null && f.PagaEm == null && f.InadimplenciaAvisadaEm == null && f.Vencimento < hoje)]);

    public Task<IReadOnlyList<CartaoId>> ListarCartoesComLembreteAEnviarAsync(DateOnly hoje, int antecedenciaDias, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CartaoId>>([.. LembretesAEnviar(hoje, antecedenciaDias).Select(f => f.CartaoId).Distinct()]);

    public Task<IReadOnlyList<Fatura>> ListarLembretesAEnviarAsync(CartaoId cartaoId, DateOnly hoje, int antecedenciaDias, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Fatura>>([.. LembretesAEnviar(hoje, antecedenciaDias).Where(f => f.CartaoId == cartaoId).OrderBy(f => f.Vencimento)]);

    /// <summary>Mesma seleção do repositório real (specs/028-notificacoes-clientes, data-model §3).</summary>
    private IEnumerable<Fatura> LembretesAEnviar(DateOnly hoje, int antecedenciaDias) => Faturas.Where(f =>
        f.LiberadaEm != null && f.PagaEm == null && f.LembreteVencimentoEm == null && f.Vencimento >= hoje && f.Vencimento <= hoje.AddDays(antecedenciaDias));

    private ConsultasCartoes? _bandeiras;

    /// <summary>Catálogo de bandeiras e cartão ativo (contrato 1.3.0; specs/028-notificacoes-clientes).</summary>
    public ConsultasCartoes Bandeiras => _bandeiras ??= new(this, this, Calendario, Relogio);

    public PagarCobranca PagarCobranca(LoggerCapturado<PagarCobranca>? logger = null) =>
        new(this, this, PagamentosCartoes(), this, this, Calendario, Relogio, logger ?? new LoggerCapturado<PagarCobranca>());

    public ObterFatura ObterFatura() => new(this, this, new MonitorDeOpcoes<CartoesOptions>(Opcoes), Calendario, Relogio);

    public PagarFatura PagarFatura() =>
        new(this, this, this, Movimentacao, this, Saida, ApuracaoNoFechamento(), ObterFatura(), new MonitorDeOpcoes<CartoesOptions>(Opcoes), Calendario, Relogio, MetricasCartoes, new LoggerCapturado<PagarFatura>());

    public AnteciparRecebivel AnteciparRecebivel() =>
        new(this, this, Movimentacao, this, Calendario, Relogio, MetricasCobrancas, new LoggerCapturado<AnteciparRecebivel>());

    public ProcessarRecebiveisDoDia ProcessarRecebiveisDoDia(LoggerCapturado<ProcessarRecebiveisDoDia>? logger = null) =>
        new(this, Movimentacao, this, Calendario, Relogio, MetricasProcessamentoRecebiveis, logger ?? new LoggerCapturado<ProcessarRecebiveisDoDia>());

    public ExpirarCobrancas ExpirarCobrancas(LoggerCapturado<ExpirarCobrancas>? logger = null) =>
        new(this, this, this, Calendario, Relogio, MetricasProcessamentoRecebiveis, logger ?? new LoggerCapturado<ExpirarCobrancas>());

    public ProcessarCartoesDoDia ProcessarCartoesDoDia(LoggerCapturado<ProcessarCartoesDoDia>? logger = null) =>
        new(this, this, this, Saida, ApuracaoNoFechamento(), new MonitorDeOpcoes<CartoesOptions>(Opcoes), Calendario, Relogio, MetricasProcessamentoCartoes, logger ?? new LoggerCapturado<ProcessarCartoesDoDia>());

    public Task IniciarAsync(CancellationToken cancellationToken)
    {
        Assert.False(_emTransacao, "Transação já iniciada.");
        _emTransacao = true;
        return Task.CompletedTask;
    }

    public Task<ResultadoGravacao> ConfirmarAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Confirmar(Confirmacoes, ResultadoGravacao.Ok));

    Task<ResultadoGravacaoCartoes> IUnidadeDeCartoes.ConfirmarAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Confirmar(ConfirmacoesCartoes, ResultadoGravacaoCartoes.Ok));

    private T Confirmar<T>(Queue<T> forcados, T ok)
        where T : struct, Enum
    {
        Assert.True(_emTransacao, "Sem transação.");
        _emTransacao = false;
        var resultado = forcados.TryDequeue(out var forcado) ? forcado : ok;
        if (resultado.Equals(ok))
        {
            _pendentes.ForEach(gravar => gravar());
        }

        _pendentes.Clear();
        _novas.Clear();
        _dividasNovas.Clear();
        _lancamentosNovos.Clear();
        _efeitosNovos.Clear();
        return resultado;
    }

    public Task DesfazerAsync(CancellationToken cancellationToken)
    {
        _emTransacao = false;
        _pendentes.Clear();
        _novas.Clear();
        _dividasNovas.Clear();
        _lancamentosNovos.Clear();
        _efeitosNovos.Clear();
        Desfeitas++;
        return Task.CompletedTask;
    }

    private static TitularIdentidade Titular(UsuarioComCarteira u) => u.ParaTitular();

    public Task<TitularIdentidade?> ObterTitularAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        Task.FromResult(Usuarios.Find(x => x.Id == usuarioId)?.ParaTitular());

    public Task<UsuarioEncontrado?> ObterPorDocumentoAsync(string documento, CancellationToken cancellationToken) =>
        Task.FromResult(Usuarios.Find(u => u.Documento == documento) is { } u ? new UsuarioEncontrado(u.Id, u.NomeCompleto, u.Documento, u.TipoConta) : null);

    public Task<IReadOnlyDictionary<UsuarioId, TitularIdentidade>> ObterTitularesAsync(IReadOnlyCollection<UsuarioId> usuarios, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<UsuarioId, TitularIdentidade>>(
            Usuarios.Where(u => usuarios.Contains(u.Id)).ToDictionary(u => u.Id, Titular));

    public Resultado<string> NormalizarDocumento(string? documento, string campo) =>
        Documento.CriarSemTipo(documento, campo) is var d && d.Sucesso ? Resultado.Ok(d.Valor.Valor) : Resultado.Falha<string>(d.Erros);

    public string OcultarDocumento(string documento) => Documento.Ocultar(documento);

    Task<CarteiraDoUsuario?> IConsultasContas.ObterCarteiraDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken)
    {
        var u = Usuarios.Find(x => x.Id == usuarioId);
        return Task.FromResult(u is null ? null : new CarteiraDoUsuario(u.Carteira.Id, u.Id, u.Carteira.Saldo, u.Carteira.Moeda, u.Carteira.AtualizadoEm, new DadosContaBancaria("001", "One Bank", "0001", "00000001", "6", u.Carteira.TipoContaBancaria)));
    }

    Task<IReadOnlyDictionary<CarteiraId, UsuarioId>> IConsultasContas.ObterUsuariosDasCarteirasAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<CarteiraId, UsuarioId>>(Usuarios.Where(u => carteiras.Contains(u.Carteira.Id)).ToDictionary(u => u.Carteira.Id, u => u.Id));

    Task<PaginaRazao> IConsultasContas.ObterRazaoAsync(CarteiraId carteiraId, DirecaoLancamento? direcao, int deslocamento, int quantidade, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<Cartao?> ICartaoRepositorio.ObterDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        Task.FromResult(Cartoes.Find(c => c.UsuarioId == usuarioId));

    public Task<Cartao?> BloquearAsync(CartaoId cartaoId, CancellationToken cancellationToken) => Bloquear(cartaoId.Valor, Cartoes.Find(c => c.Id == cartaoId));

    public void Adicionar(Cartao cartao) => _pendentes.Add(() => Cartoes.Add(cartao));

    public Task<decimal> SomarComprasALancarAsync(CartaoId cartaoId, CancellationToken cancellationToken) =>
        Task.FromResult(ALancar().Where(c => c.CartaoId == cartaoId).Sum(c => c.Valor));

    public void Adicionar(Cobranca cobranca) => _pendentes.Add(() =>
    {
        Cobrancas.Add(cobranca);
        if (cobranca.Emissao is { } emissao)
        {
            Emissoes.Add(emissao); // cobranca.emitida (specs/028-notificacoes-clientes)
        }
    });

    public Task<IReadOnlyList<CobrancaId>> ListarVencidasAsync(DateOnly hoje, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CobrancaId>>([.. Cobrancas.Where(c => c.Status == StatusCobranca.Pendente && c.ValidaAte < hoje).Select(c => c.Id)]);

    public void PublicarEncerramento(Cobranca cobranca) => _pendentes.Add(() => Encerramentos.Add(cobranca.Encerramento!));

    /// <summary>Eventos de encerramento sem pagamento confirmados (specs/030-cobrancas-recebidas, R7).</summary>
    public List<EncerramentoCobranca> Encerramentos { get; } = [];

    /// <summary>Eventos de emissão confirmados (specs/028-notificacoes-clientes, R8).</summary>
    public List<CobrancaEmitida> Emissoes { get; } = [];

    public Task<Cobranca?> BloquearAsync(CobrancaId cobrancaId, CancellationToken cancellationToken) => Bloquear(cobrancaId.Valor, Cobrancas.Find(c => c.Id == cobrancaId));

    public void Adicionar(AutorizacaoCartao autorizacao) => _pendentes.Add(() => Autorizacoes.Add(autorizacao));

    public void Adicionar(CompraCartao compra) => _pendentes.Add(() => Compras.Add(compra));

    public void Adicionar(ExecucaoPagamento execucao) => _pendentes.Add(() =>
    {
        Recebiveis.Add(execucao.Recebivel);
        Eventos.Add(execucao.Evento);
    });

    public bool EmTransacao => _emTransacao;

    public Task<AutorizacaoAprovadaPorChave?> ObterAprovadoPorChaveAsync(UsuarioId pagador, Guid chaveIdempotencia, CancellationToken cancellationToken)
    {
        var a = Autorizacoes.Find(x => x.PagadorUsuarioId == pagador && x.ChaveIdempotencia == chaveIdempotencia && x.Resultado == ResultadoAutorizacao.Aprovada);
        var compra = a is null ? null : Compras.Find(c => c.AutorizacaoId == a.Id);
        return Task.FromResult(a is null || compra is null
            ? null
            : new AutorizacaoAprovadaPorChave(a.CobrancaId, a.Valor, a.CodigoBandeira!, a.UltimosDigitos, a.CodigoAutorizacao!, compra.Estabelecimento, a.CriadoEm, a.Parcelas, a.Total));
    }

    public Task<DadosCobranca?> ObterAsync(CobrancaId cobrancaId, CancellationToken cancellationToken) =>
        Task.FromResult(Cobrancas.Where(c => c.Id == cobrancaId).Select(Projetar).SingleOrDefault());

    public Task<DadosCobranca?> ObterPorCodigoAsync(CodigoCobranca codigo, CancellationToken cancellationToken) =>
        Task.FromResult(Cobrancas.Where(c => c.Codigo == codigo).Select(Projetar).SingleOrDefault());

    public Task<Pagina<DadosCobranca>> ListarDoLojistaAsync(UsuarioId lojista, StatusCobranca? status, int deslocamento, int quantidade, CancellationToken cancellationToken) =>
        Listar(c => c.LojistaUsuarioId == lojista, status, deslocamento, quantidade);

    public Task<Pagina<DadosCobranca>> ListarDaDestinatariaAsync(UsuarioId destinataria, StatusCobranca? status, int deslocamento, int quantidade, CancellationToken cancellationToken) =>
        Listar(c => c.DestinatarioUsuarioId == destinataria, status, deslocamento, quantidade);

    private Task<Pagina<DadosCobranca>> Listar(Func<Cobranca, bool> filtro, StatusCobranca? status, int deslocamento, int quantidade)
    {
        var todas = Cobrancas.Where(filtro).Select(Projetar).Where(c => status is null || c.Status == status).ToList();
        return Task.FromResult(new Pagina<DadosCobranca>([.. todas.Skip(deslocamento).Take(quantidade)], todas.Count));
    }

    public Task<Fatura> ObterOuAbrirNaoPagaAsync(CartaoId cartaoId, CompetenciaFatura competencia, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var fatura = Faturas.Find(f => f.CartaoId == cartaoId && f.Competencia == competencia.PrimeiroDiaDoMes && f.PagaEm is null && f.EncerradaEm is null)
            ?? _novas.Find(f => f.CartaoId == cartaoId && f.Competencia == competencia.PrimeiroDiaDoMes);
        if (fatura is null)
        {
            var ultima = Faturas.Where(f => f.CartaoId == cartaoId && f.Competencia == competencia.PrimeiroDiaDoMes).Select(f => (int)f.Sequencia).DefaultIfEmpty(0).Max();
            fatura = Fatura.Abrir(cartaoId, competencia, (short)(ultima + 1), agora);
            var nova = fatura;
            _novas.Add(nova);
            _pendentes.Add(() =>
            {
                Faturas.Add(nova);
                _novas.Remove(nova);
            });
        }

        return Task.FromResult(fatura);
    }

    public Task<Fatura?> ObterAsync(CartaoId cartaoId, CompetenciaFatura competencia, short sequencia, CancellationToken cancellationToken) =>
        Task.FromResult(Faturas.Find(f => f.CartaoId == cartaoId && f.Competencia == competencia.PrimeiroDiaDoMes && f.Sequencia == sequencia));

    public Task<FaturaPagaPorChave?> ObterPagaPorChaveAsync(CartaoId cartaoId, Guid chaveIdempotencia, CancellationToken cancellationToken)
    {
        var fatura = Faturas.Find(f => f.CartaoId == cartaoId && f.ChaveIdempotencia == chaveIdempotencia);
        return Task.FromResult(fatura is null
            ? null
            : new FaturaPagaPorChave(CompetenciaFatura.DoMes(fatura.Competencia), fatura.Sequencia, fatura.ValorPago ?? 0m, fatura.Parcial));
    }

    public Task<bool> ExisteVencidaAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken) =>
        Task.FromResult(Faturas.Exists(f => f.CartaoId == cartaoId && f.Situacao(hoje) == SituacaoFatura.Vencida));

    public Task<IReadOnlyList<CartaoId>> ListarCartoesAProcessarAsync(DateOnly hoje, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CartaoId>>([.. Faturas
            .Where(f => f.LiberadaEm is null && f.PagaEm is null && f.EncerradaEm is null && (f.Fechamento < hoje || ALancar().Any(c => c.FaturaId == f.Id && c.DataCompra < hoje)))
            .Select(f => f.CartaoId).Distinct()]);

    public Task<IReadOnlyList<FaturaAProcessar>> ListarNaoLiberadasAsync(CartaoId cartaoId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FaturaAProcessar>>([.. Faturas
            .Where(f => f.CartaoId == cartaoId && f.LiberadaEm is null && f.PagaEm is null && f.EncerradaEm is null)
            .Select(f => new FaturaAProcessar(f, [.. ALancar().Where(c => c.FaturaId == f.Id)]))]);

    public void Adicionar(LancamentoFatura lancamento)
    {
        _lancamentosNovos.Add(lancamento);
        _pendentes.Add(() =>
        {
            LancamentosFatura.Add(lancamento);
            _lancamentosNovos.Remove(lancamento);
        });
    }

    /// <summary>Lançamentos incluídos na unidade de trabalho e ainda não confirmados, como o Local do EF.</summary>
    private readonly List<LancamentoFatura> _lancamentosNovos = [];

    public Task<IReadOnlyList<ParcelaEstornada>> ListarParcelasAsync(CompraCartaoId compraId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ParcelaEstornada>>([.. LancamentosFatura
            .Where(l => l.CompraId == compraId && l.Tipo == TipoLancamentoFatura.Compra)
            .OrderBy(l => l.NumeroParcela)
            .Select(l => new ParcelaEstornada(Faturas.Concat(_novas).Single(f => f.Id == l.FaturaId), l))]);

    public Task<IReadOnlyList<LancamentoFatura>> ListarCreditosAsync(FaturaId faturaId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LancamentoFatura>>([.. LancamentosFatura.Concat(_lancamentosNovos)
            .Where(l => l.FaturaId == faturaId && l.Tipo == TipoLancamentoFatura.CreditoEstorno)
            .OrderBy(l => l.LancadoEm).ThenBy(l => l.Id.Valor)]);

    /// <summary>Quantas vezes a localização de faturas foi consultada (specs/029-notificacoes-frontend, T004).</summary>
    public int LocalizacoesDeFaturas { get; private set; }

    public Task<IReadOnlyList<PosicaoFatura>> LocalizarAsync(UsuarioId titular, IReadOnlyCollection<FaturaId> faturas, CancellationToken cancellationToken)
    {
        LocalizacoesDeFaturas++;
        var doTitular = Cartoes.Where(c => c.UsuarioId == titular).Select(c => c.Id).ToHashSet();
        return Task.FromResult<IReadOnlyList<PosicaoFatura>>([.. Faturas
            .Where(f => faturas.Contains(f.Id) && doTitular.Contains(f.CartaoId))
            .Select(f => new PosicaoFatura(f.Id, f.Competencia, f.Sequencia))]);
    }

    public Task<IReadOnlyList<Fatura>> ListarAsync(CartaoId cartaoId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Fatura>>([.. Faturas.Where(f => f.CartaoId == cartaoId).OrderByDescending(f => f.Competencia).ThenByDescending(f => f.Sequencia)]);

    /// <summary>Como o repositório real: os parcelados com a parcela e o quanto falta (specs/026-parcelamento-compras, R9).</summary>
    public Task<IReadOnlyList<ItemFatura>> ListarLancamentosAsync(FaturaId faturaId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ItemFatura>>([.. LancamentosFatura.Where(l => l.FaturaId == faturaId).Select(ItemDe)]);

    private ItemFatura ItemDe(LancamentoFatura l)
    {
        if (l.Tipo != TipoLancamentoFatura.Compra || l.QuantidadeParcelas <= 1)
        {
            return new ItemFatura(l.Estabelecimento, l.Descricao, l.Valor, l.DataCompra, Tipo: l.Tipo, TaxaPercentual: l.TaxaPercentual);
        }

        var seguintes = LancamentosFatura.Where(o => o.Tipo == TipoLancamentoFatura.Compra && o.CompraId == l.CompraId && o.NumeroParcela > l.NumeroParcela).ToList();
        var naoPagas = seguintes.Where(o => Faturas.Single(f => f.Id == o.FaturaId).PagaEm is null).ToList();
        return new ItemFatura(
            l.Estabelecimento, l.Descricao, l.Valor, l.DataCompra,
            new ParcelaDoItem(l.NumeroParcela, l.QuantidadeParcelas),
            new RestanteDoItem(naoPagas.Sum(o => o.Valor), naoPagas.Count, seguintes.Count - naoPagas.Count));
    }

    public async Task<RecebivelBloqueado?> BloquearAsync(RecebivelId recebivelId, CancellationToken cancellationToken)
    {
        var recebivel = await Bloquear(recebivelId.Valor, Recebiveis.Find(r => r.Id == recebivelId));
        return recebivel is null ? null : new RecebivelBloqueado(recebivel, "Café");
    }

    public Task<RecebivelId?> ObterPorChaveAsync(UsuarioId lojista, Guid chaveIdempotencia, CancellationToken cancellationToken) =>
        Task.FromResult<RecebivelId?>(Recebiveis.Find(r => r.LojistaUsuarioId == lojista && r.ChaveIdempotencia == chaveIdempotencia)?.Id);

    public Task<IReadOnlyList<RecebivelId>> ListarDevidosAsync(DateOnly hoje, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RecebivelId>>([.. Recebiveis.Where(r => r.Situacao == SituacaoRecebivel.Pendente && !r.Suspenso && r.DataPrevista <= hoje).Select(r => r.Id)]);

    public async Task<RecebivelBloqueado?> BloquearDaCobrancaAsync(CobrancaId cobrancaId, CancellationToken cancellationToken)
    {
        var recebivel = Recebiveis.Find(r => r.CobrancaId == cobrancaId);
        if (recebivel is null)
        {
            return null;
        }

        return await BloquearAsync(recebivel.Id, cancellationToken);
    }

    public Task<EstornoCobranca?> ObterEstornoAsync(EstornoRef estornoId, CancellationToken cancellationToken) =>
        Task.FromResult(EstornosCobranca.Concat(_efeitosNovos).SingleOrDefault(e => e.EstornoId == estornoId));

    public void Adicionar(EstornoCobranca estorno)
    {
        _efeitosNovos.Add(estorno);
        _pendentes.Add(() =>
        {
            EstornosCobranca.Add(estorno);
            _efeitosNovos.Remove(estorno);
        });
    }

    private readonly List<EstornoCobranca> _efeitosNovos = [];

    public Task<IReadOnlyDictionary<CobrancaId, DadosEstornoCobrador>> ObterDadosEstornoAsync(IReadOnlyCollection<CobrancaId> cobrancas, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<CobrancaId, DadosEstornoCobrador>>(Recebiveis
            .Where(r => cobrancas.Contains(r.CobrancaId))
            .ToDictionary(
                r => r.CobrancaId,
                r => new DadosEstornoCobrador(r.ValorRecebido, EstornosCobranca.Where(e => e.CobrancaId == r.CobrancaId).ToDictionary(e => e.EstornoId.Valor, e => e.Valor))));

    // IEstornoRepositorio (specs/027-pagamento-parcial-estorno)
    public Task<CompraEstornavel?> ObterCompraDaCobrancaAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken) =>
        Task.FromResult(Compras.Where(c => c.CobrancaId == cobranca).Select(Estornavel).SingleOrDefault());

    public Task<CompraEstornavel?> ObterCompraDaAutorizacaoAsync(AutorizacaoBandeiraId autorizacao, CancellationToken cancellationToken) =>
        Task.FromResult(Compras.Select(Estornavel).SingleOrDefault(c => c.AutorizacaoBandeiraId == autorizacao));

    public Task<ReferenciaEstorno?> ObterReferenciaAsync(EstornoId estornoId, CancellationToken cancellationToken) =>
        Task.FromResult(Estornos.Where(e => e.Id == estornoId).Select(e => new ReferenciaEstorno(e.CobrancaId, e.CartaoId)).SingleOrDefault());

    public Task<Estorno?> ObterAsync(EstornoId estornoId, CancellationToken cancellationToken) =>
        Task.FromResult(Estornos.Find(e => e.Id == estornoId));

    public Task<Estorno?> ObterAtivoAsync(CompraCartaoId compraId, CancellationToken cancellationToken) =>
        Task.FromResult(Estornos.SingleOrDefault(e => e.CompraId == compraId && e.Ativo));

    public Task<Estorno?> ObterUltimoExpiradoAsync(CompraCartaoId compraId, CancellationToken cancellationToken) =>
        Task.FromResult(Estornos.Where(e => e.CompraId == compraId && e.Estado == SituacaoEstorno.Expirado).OrderByDescending(e => e.SolicitadoEm).FirstOrDefault());

    public Task<bool> IdDaBandeiraEmUsoAsync(EstornoBandeiraId estornoBandeiraId, CancellationToken cancellationToken) =>
        Task.FromResult(Estornos.Any(e => e.EstornoBandeiraId == estornoBandeiraId));

    public Task<Estorno?> ObterPorChaveAsync(CompraCartaoId compraId, Guid chaveIdempotencia, CancellationToken cancellationToken) =>
        Task.FromResult(Estornos.SingleOrDefault(e => e.CompraId == compraId && e.ChaveIdempotencia == chaveIdempotencia));

    public Task<IReadOnlyList<Estorno>> ListarMaisRecentesAsync(IReadOnlyCollection<ReferenciaCobranca> cobrancas, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Estorno>>([.. Estornos.Where(e => cobrancas.Contains(e.CobrancaId)).GroupBy(e => e.CobrancaId)
            .Select(g => g.OrderByDescending(e => e.SolicitadoEm).ThenByDescending(e => e.Id.Valor).First())]);

    public Task<IReadOnlyList<Estorno>> ListarMaisRecentesDasComprasAsync(IReadOnlyCollection<CompraCartaoId> compras, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Estorno>>([.. Estornos.Where(e => compras.Contains(e.CompraId)).GroupBy(e => e.CompraId)
            .Select(g => g.OrderByDescending(e => e.SolicitadoEm).ThenByDescending(e => e.Id.Valor).First())]);

    public Task<IReadOnlyList<EstornoId>> ListarAExpirarAsync(DateTimeOffset enviadosAntesDe, int lote, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EstornoId>>([.. Estornos
            .Where(e => e.Estado == SituacaoEstorno.AguardandoBandeira && e.EnviadoEm < enviadosAntesDe)
            .OrderBy(e => e.EnviadoEm).Take(lote).Select(e => e.Id)]);

    public Task<bool> AvisoProcessadoAsync(AvisoEstornoBandeiraId avisoId, CancellationToken cancellationToken) =>
        Task.FromResult(AvisosEstorno.Exists(a => a.AvisoId == avisoId));

    public void Adicionar(Estorno estorno) => _pendentes.Add(() => Estornos.Add(estorno));

    public void Adicionar(AvisoEstorno aviso) => _pendentes.Add(() => AvisosEstorno.Add(aviso));

    private CompraEstornavel Estornavel(CompraCartao compra) =>
        new(compra, Autorizacoes.Find(a => a.Id == compra.AutorizacaoId)?.AutorizacaoBandeiraId);

    public Task<DadosRecebivel?> ObterAsync(UsuarioId lojista, RecebivelId recebivelId, CancellationToken cancellationToken) =>
        Task.FromResult(Recebiveis.Where(r => r.LojistaUsuarioId == lojista && r.Id == recebivelId).Select(Projetar).SingleOrDefault());

    public Task<Pagina<DadosRecebivel>> ListarAsync(UsuarioId lojista, SituacaoRecebivel? situacao, int deslocamento, int quantidade, CancellationToken cancellationToken)
    {
        var todos = Recebiveis.Where(r => r.LojistaUsuarioId == lojista && (situacao is null || r.Situacao == situacao)).Select(Projetar).ToList();
        return Task.FromResult(new Pagina<DadosRecebivel>([.. todos.Skip(deslocamento).Take(quantidade)], todos.Count));
    }

    bool ICarteiraRepositorio.EmTransacao => _emTransacao;

    async Task<IReadOnlyList<Carteira>> ICarteiraRepositorio.BloquearAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken)
    {
        var bloqueadas = new List<Carteira>();
        foreach (var carteiraId in carteiras.OrderBy(c => c.Valor))
        {
            if (await Bloquear(carteiraId.Valor, Usuarios.Find(u => u.Carteira.Id == carteiraId)?.Carteira) is { } carteira)
            {
                bloqueadas.Add(carteira);
            }
        }

        return bloqueadas;
    }

    Carteira? ICarteiraRepositorio.JaBloqueada(CarteiraId carteiraId) => null;

    void ICarteiraRepositorio.Adicionar(Lancamento lancamento) => _pendentes.Add(() => Lancamentos.Add(lancamento));

    void ICarteiraRepositorio.AdicionarNova(Carteira carteira, Lancamento? abertura) => throw new NotSupportedException();

    Task<IReadOnlyList<Divida>> ICarteiraRepositorio.ListarDividasAbertasAsync(CarteiraId carteiraId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Divida>>([.. Dividas.Concat(_dividasNovas).Where(d => d.CarteiraId == carteiraId && !d.Quitada).OrderBy(d => d.CriadaEm)]);

    void ICarteiraRepositorio.Adicionar(Divida divida)
    {
        _dividasNovas.Add(divida);
        _pendentes.Add(() =>
        {
            Dividas.Add(divida);
            _dividasNovas.Remove(divida);
        });
    }

    void ICarteiraRepositorio.Adicionar(PagamentoDivida pagamento) => _pendentes.Add(() => PagamentosDivida.Add(pagamento));

    /// <summary>Movimentação real de Contas sobre as carteiras em memória (specs/019-modulo-contas, research R4).</summary>
    public IMovimentacaoContas Movimentacao => new MovimentacaoContas(this, (MetricasContas)_metricasContas.Instancia);

    private Task<T?> Bloquear<T>(Guid id, T? entidade)
        where T : class
    {
        Assert.True(_emTransacao, "Bloqueio fora de transação.");
        if (FalharAoBloquear == id)
        {
            throw new InvalidOperationException("Falha de teste.");
        }

        AoBloquear?.Invoke();
        return Task.FromResult(entidade);
    }

    private IEnumerable<CompraCartao> ALancar() => Compras.Where(c => !LancamentosFatura.Exists(l => l.CompraId == c.Id && l.Tipo == TipoLancamentoFatura.Compra));

    private UsuarioComCarteira Criar(string nome, string documento, TipoConta tipo, decimal saldo)
    {
        var usuario = UsuarioComCarteira.Criar(nome, Email.Criar($"{Guid.NewGuid():N}@exemplo.com.br").Valor, Documento.Criar(documento, tipo).Valor, "hash", ContasDeTeste.Corrente(Usuarios.Count + 1), saldo, Relogio.Agora);
        Usuarios.Add(usuario);
        return usuario;
    }

    private DadosCobranca Projetar(Cobranca c)
    {
        var lojista = Usuarios.Find(u => u.Id == c.LojistaUsuarioId)!;
        return new DadosCobranca(c.Id, c.Codigo, c.LojistaUsuarioId, lojista.NomeCompleto, lojista.Documento, c.Valor, c.Descricao, c.StatusEm(Calendario.Hoje(Relogio.Agora).Data), c.CriadoEm, c.PagaEm, c.CanceladaEm,
            c.PagadorUsuarioId, c.CodigoBandeira, c.UltimosDigitosCartao, c.CodigoAutorizacao, c.UltimaRecusaMotivo, c.UltimaRecusaEm,
            c.DestinatarioUsuarioId,
            Usuarios.Find(u => u.Id == c.DestinatarioUsuarioId) is { } d ? new DestinatarioCobranca(d.Id, d.NomeCompleto, Documento.Ocultar(d.Documento)) : null,
            c.ValidaAte, c.RecusadaEm);
    }

    private static DadosRecebivel Projetar(Recebivel r) =>
        new(r.Id, r.CobrancaId, "Café", r.Situacao, r.ValorBruto, r.Taxa, r.ValorLiquido, r.DataPrevista, r.RecebidoEm, r.CriadoEm, r.Suspenso);
}
