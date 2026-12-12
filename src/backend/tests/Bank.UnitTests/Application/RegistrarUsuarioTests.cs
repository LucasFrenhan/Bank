using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Contas.Application.Abertura;
using Bank.Modulos.Contas.Application.Abstracoes;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Bancos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Bank.Modulos.Identidade.Application.Usuarios;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Bank.UnitTests.Application;

/// <summary>
/// Cadastro orquestrado entre Identidade e Contas (specs/003-usuarios-carteiras US1; specs/018-modulo-identidade,
/// research R6): a parte de Identidade é a real (<see cref="CadastroIdentidade"/>), sobre dublês do repositório, do
/// hasher e da unidade de trabalho; a abertura de conta é a real de Contas (<see cref="AberturaContas"/>), sobre dublês do
/// gerador de número e das carteiras (specs/019-modulo-contas, research R7).
/// </summary>
public sealed class RegistrarUsuarioTests : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 17, 18, 0, 0, TimeSpan.Zero);

    private readonly RepositorioFalso _repositorio = new();
    private readonly CarteirasFalsas _carteiras = new();
    private readonly UnidadeGenericaFalsa _unidade = new();
    private readonly GeradorNumeroContaFalso _gerador = new(7);
    private readonly HasherFalso _hasher = new();
    private readonly MetricasCapturadas _metricas = new();
    private readonly RegistrarUsuario _casoDeUso;

    public RegistrarUsuarioTests()
    {
        _unidade.Participantes.Add((_repositorio.Confirmar, _repositorio.Desfazer));
        _unidade.Participantes.Add((_carteiras.Confirmar, _carteiras.Desfazer));

        var identidade = new CadastroIdentidade(
            _repositorio, _hasher, new RelogioFixo(Agora), _metricas.Metricas, NullLogger<CadastroIdentidade>.Instance);

        // Abertura de conta real do módulo Contas sobre dublês do gerador e das carteiras (specs/019-modulo-contas, research R7).
        var contas = new AberturaContas(_gerador, _carteiras, Options.Create(new SaldoInicialOptions { PessoaFisica = 10m, PessoaJuridica = 0m }));

        _casoDeUso = new RegistrarUsuario(identidade, _unidade, contas);
    }

    public void Dispose() => _metricas.Dispose();

    [Fact]
    public async Task Executar_PessoaFisicaValida_CriaComSaldoDasOpcoes()
    {
        var resultado = await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None);

        Assert.True(resultado.Sucesso);
        var registrado = resultado.Valor;
        Assert.Equal("lucas@exemplo.com.br", registrado.Email);
        Assert.Equal("52998224725", registrado.Documento);
        Assert.Equal(TipoConta.PessoaFisica, registrado.TipoConta);
        Assert.Equal("10.00", registrado.SaldoInicial.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("BRL", registrado.Moeda);
        Assert.Single(_repositorio.Usuarios);
    }

    [Fact]
    public async Task Executar_PessoaJuridicaValida_CriaComSaldoZero()
    {
        var comando = new RegistrarUsuarioComando("Empresa Exemplo Ltda", "contato@exemplo.com.br", "12.abc.345/01de-35", "PessoaJuridica", "SenhaForte@123");

        var registrado = (await _casoDeUso.ExecutarAsync(comando, CancellationToken.None)).Valor;

        Assert.Equal("12ABC34501DE35", registrado.Documento);
        Assert.Equal(0.00m, registrado.SaldoInicial);
    }

    [Fact]
    public async Task Executar_TodosOsCamposInvalidos_DevolveTodosOsErrosDeUmaVez()
    {
        var resultado = await _casoDeUso.ExecutarAsync(new RegistrarUsuarioComando(" ", "invalido", "123", "PF", "fraca"), CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.All(resultado.Erros, e => Assert.Equal(TipoErro.Validacao, e.Tipo));
        Assert.Equal(
            ["documento", "email", "nomeCompleto", "senha", "tipoConta"],
            resultado.Erros.Select(e => e.Campo!).Distinct().Order(StringComparer.Ordinal));
        Assert.Empty(_repositorio.Usuarios);
        Assert.Equal(0, _unidade.Inicios);
    }

    [Fact]
    public async Task Executar_EmailJaExistente_EmailJaCadastrado()
    {
        await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None);

        var resultado = await _casoDeUso.ExecutarAsync(ComandoPf(email: "LUCAS@exemplo.com.br", documento: "12345678909"), CancellationToken.None);

        Assert.Equal(ErrosUsuario.EmailJaCadastrado, Assert.Single(resultado.Erros));
    }

    [Fact]
    public async Task Executar_DocumentoJaExistente_DocumentoJaCadastrado()
    {
        await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None);

        var resultado = await _casoDeUso.ExecutarAsync(ComandoPf(email: "outro@exemplo.com.br", documento: "529.982.247-25"), CancellationToken.None);

        Assert.Equal(ErrosUsuario.DocumentoJaCadastrado, Assert.Single(resultado.Erros));
    }

    [Theory]
    [InlineData("ux_usuarios_email", "email-ja-cadastrado")]
    [InlineData("ux_usuarios_documento", "documento-ja-cadastrado")]
    public async Task Executar_ViolacaoDeUnicidadeNaBase_TraduzParaConflito(string restricao, string codigo)
    {
        _unidade.DuplicidadeForcada = restricao;

        var resultado = await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None);

        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(codigo, erro.Codigo);
        Assert.Equal(TipoErro.Conflito, erro.Tipo);
        Assert.Empty(_metricas.Medicoes);
        Assert.Empty(_repositorio.Usuarios); // nada fica: nem usuário nem carteira (FR-004)
        Assert.Empty(_carteiras.Carteiras);
    }

    [Fact]
    public async Task Executar_ViolacaoDeRestricaoDesconhecida_FalhaInesperada()
    {
        _unidade.DuplicidadeForcada = "ux_outra";

        await Assert.ThrowsAsync<InvalidOperationException>(() => _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None));
    }

    [Fact]
    public async Task Executar_SenhaNuncaChegaAoRepositorioEmTexto()
    {
        await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None);

        Assert.Equal("hash:SenhaForte@123", _repositorio.Usuarios[0].SenhaHash);
        Assert.NotEqual("SenhaForte@123", _repositorio.Usuarios[0].SenhaHash);
    }

    [Fact]
    public async Task Executar_Sucesso_IncrementaMetricaComTipoConta()
    {
        await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None);

        var medicao = Assert.Single(_metricas.Medicoes);
        Assert.Equal("bank.usuarios.cadastros", medicao.Nome);
        Assert.Equal(1, medicao.Valor);
        Assert.Equal("PessoaFisica", medicao.Tags["tipo_conta"]);
    }

    [Fact]
    public async Task Executar_Sucesso_CriaContaCorrenteNoOneBankComNumeroDoGerador()
    {
        await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None);

        var carteira = Assert.Single(_carteiras.Carteiras);
        Assert.Equal("001", carteira.CodigoBanco);
        Assert.Equal("0001", carteira.Agencia);
        Assert.Equal("00000007", carteira.NumeroConta);
        Assert.Equal(ContaBancaria.CalcularDigito("0001", "00000007"), carteira.DigitoConta);
        Assert.Equal(TipoContaBancaria.ContaCorrente, carteira.TipoContaBancaria);
        Assert.Equal(1, _gerador.Chamadas);
    }

    [Fact]
    public async Task Executar_Sucesso_CarteiraDoUsuarioComOMesmoInstante()
    {
        var registrado = (await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None)).Valor;

        var carteira = Assert.Single(_carteiras.Carteiras);
        Assert.Equal(registrado.UsuarioId, carteira.UsuarioId);
        Assert.Equal(registrado.CarteiraId, carteira.Id);
        Assert.Equal(Agora, _repositorio.Usuarios[0].CriadoEm);
    }

    [Fact]
    public async Task Executar_SaldoInicialPositivo_GravaLancamentoDeAberturaJunto()
    {
        var registrado = (await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None)).Valor;

        var abertura = Assert.Single(_carteiras.Lancamentos);
        Assert.Equal(TipoLancamento.Abertura, abertura.Tipo);
        Assert.Equal(registrado.CarteiraId, abertura.CarteiraId);
        Assert.Equal(10m, abertura.Valor);
    }

    [Fact]
    public async Task Executar_SaldoInicialZero_SemLancamentoDeAbertura()
    {
        await _casoDeUso.ExecutarAsync(
            new RegistrarUsuarioComando("Empresa Exemplo Ltda", "contato@exemplo.com.br", "12.abc.345/01de-35", "PessoaJuridica", "SenhaForte@123"),
            CancellationToken.None);

        Assert.Empty(_carteiras.Lancamentos);
    }

    [Fact]
    public async Task Executar_ComandoInvalido_NaoConsomeNumeroDeConta()
    {
        await _casoDeUso.ExecutarAsync(new RegistrarUsuarioComando(" ", "invalido", "123", "PF", "fraca"), CancellationToken.None);

        Assert.Equal(0, _gerador.Chamadas);
    }

    [Fact]
    public async Task Executar_EmailJaExistente_NaoConsomeNumeroDeConta()
    {
        await _casoDeUso.ExecutarAsync(ComandoPf(), CancellationToken.None);

        await _casoDeUso.ExecutarAsync(ComandoPf(documento: "12345678909"), CancellationToken.None);

        Assert.Equal(1, _gerador.Chamadas);
    }

    private static RegistrarUsuarioComando ComandoPf(string email = "Lucas@Exemplo.com.br", string documento = "529.982.247-25") =>
        new("Lucas Silva", email, documento, "PessoaFisica", "SenhaForte@123");

    /// <summary>Carteiras e lançamentos do cadastro, pendentes até a unidade de trabalho confirmar.</summary>
    private sealed class CarteirasFalsas : ICarteiraRepositorio
    {
        private readonly List<Carteira> _pendentes = [];
        private readonly List<Lancamento> _lancamentosPendentes = [];

        public List<Carteira> Carteiras { get; } = [];

        public List<Lancamento> Lancamentos { get; } = [];

        public bool EmTransacao => true;

        public Task<IReadOnlyList<Carteira>> BloquearAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Carteira? JaBloqueada(CarteiraId carteiraId) => throw new NotSupportedException();

        public void Adicionar(Lancamento lancamento) => throw new NotSupportedException();

        public Task<IReadOnlyList<Divida>> ListarDividasAbertasAsync(CarteiraId carteiraId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Adicionar(Divida divida) => throw new NotSupportedException();

        public void Adicionar(PagamentoDivida pagamento) => throw new NotSupportedException();

        public void AdicionarNova(Carteira carteira, Lancamento? abertura)
        {
            _pendentes.Add(carteira);
            if (abertura is not null)
            {
                _lancamentosPendentes.Add(abertura);
            }
        }

        public void Confirmar()
        {
            Carteiras.AddRange(_pendentes);
            Lancamentos.AddRange(_lancamentosPendentes);
            Desfazer();
        }

        public void Desfazer()
        {
            _pendentes.Clear();
            _lancamentosPendentes.Clear();
        }
    }
}
