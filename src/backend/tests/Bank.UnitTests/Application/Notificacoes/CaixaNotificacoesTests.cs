using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Caixa;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Notificacoes.Application.Retencao;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Options;

namespace Bank.UnitTests.Application.Notificacoes;

/// <summary>
/// Casos de uso da caixa de notificações (specs/028-notificacoes-clientes, FR-016–FR-022; research R9): validação das
/// entradas, isolamento por usuário e corte da retenção.
/// </summary>
public sealed class CaixaNotificacoesTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly UsuarioId Ana = UsuarioId.De(Guid.CreateVersion7());
    private static readonly UsuarioId Bruno = UsuarioId.De(Guid.CreateVersion7());

    private readonly CaixaEmMemoria _caixa = new();
    private readonly IOptions<NotificacoesOptions> _opcoes = Options.Create(new NotificacoesOptions());
    private readonly RelogioFixo _relogio = new(Agora);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CartoesFalsos _cartoes = new();

    private ListarNotificacoes Listar() => new(_caixa, new LocalizacaoRecursos(_cartoes), _opcoes, _relogio);

    private MarcarLida Marcar() => new(_caixa, new LocalizacaoRecursos(_cartoes), _opcoes, _relogio);

    private NotificacaoCliente Gravar(UsuarioId usuario, DateTimeOffset criadoEm)
    {
        var n = NotificacaoCliente.PagamentoCobrancaAprovado(EventoId.De(Guid.CreateVersion7()), usuario, Guid.CreateVersion7(), 10m, criadoEm);
        _caixa.Todas.Add(n);
        return n;
    }

    [Fact]
    public async Task Listar_Padroes_PrimeiraPaginaDeVinte()
    {
        var resultado = await Listar().ExecutarAsync(new ListarNotificacoesConsulta(Ana, null, null, null), Ct);

        Assert.True(resultado.Sucesso);
        Assert.Equal((1, 20), (resultado.Valor.PaginaAtual, resultado.Valor.TamanhoPagina));
        Assert.Equal((Ana, false, Agora.AddDays(-90), 0, 20), _caixa.UltimaListagem);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public async Task Listar_SomenteNaoLidas_RepassaOFiltro(string texto, bool esperado)
    {
        var resultado = await Listar().ExecutarAsync(new ListarNotificacoesConsulta(Ana, "2", "10", texto), Ct);

        Assert.True(resultado.Sucesso);
        Assert.Equal((Ana, esperado, Agora.AddDays(-90), 10, 10), _caixa.UltimaListagem);
    }

    [Theory]
    [InlineData("0", null, null, "pagina")]
    [InlineData(null, "0", null, "tamanhoPagina")]
    [InlineData(null, "101", null, "tamanhoPagina")]
    [InlineData(null, null, "sim", "somenteNaoLidas")]
    [InlineData(null, null, "1", "somenteNaoLidas")]
    public async Task Listar_EntradaInvalida_ErroNoCampo(string? pagina, string? tamanho, string? somenteNaoLidas, string campo)
    {
        var resultado = await Listar().ExecutarAsync(new ListarNotificacoesConsulta(Ana, pagina, tamanho, somenteNaoLidas), Ct);

        Assert.False(resultado.Sucesso);
        Assert.Equal([campo], resultado.Erros.Select(e => e.Campo));
        Assert.Null(_caixa.UltimaListagem);
    }

    [Fact]
    public async Task Contar_UsaOCorteDaRetencao()
    {
        _caixa.NaoLidas = 5;

        var total = await new ContarNaoLidas(_caixa, _opcoes, _relogio).ExecutarAsync(Ana, Ct);

        Assert.Equal(5, total);
        Assert.Equal((Ana, Agora.AddDays(-90)), _caixa.UltimaContagem);
    }

    [Fact]
    public async Task Marcar_PropriaNotificacao_PreencheLidaEm()
    {
        var n = Gravar(Ana, Agora.AddDays(-1));

        var resultado = await Marcar().ExecutarAsync(new MarcarLidaComando(Ana, n.Id.Valor.ToString()), Ct);

        Assert.True(resultado.Sucesso);
        Assert.Equal(Agora, resultado.Valor.Notificacao.LidaEm);
        Assert.Equal(1, _caixa.Salvamentos);
    }

    [Fact]
    public async Task Marcar_JaLida_PreservaAPrimeiraData()
    {
        var n = Gravar(Ana, Agora.AddDays(-1));
        n.MarcarLida(Agora.AddHours(-2));

        var resultado = await Marcar().ExecutarAsync(new MarcarLidaComando(Ana, n.Id.Valor.ToString()), Ct);

        Assert.Equal(Agora.AddHours(-2), resultado.Valor.Notificacao.LidaEm);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Marcar_IdInvalido_ErroNoCampo(string? id)
    {
        var resultado = await Marcar().ExecutarAsync(new MarcarLidaComando(Ana, id), Ct);

        Assert.False(resultado.Sucesso);
        Assert.Equal(["notificacaoId"], resultado.Erros.Select(e => e.Campo));
    }

    [Fact]
    public async Task Marcar_DeOutroUsuarioOuInexistente_NaoEncontrada()
    {
        var deBruno = Gravar(Bruno, Agora.AddDays(-1));

        var outro = await Marcar().ExecutarAsync(new MarcarLidaComando(Ana, deBruno.Id.Valor.ToString()), Ct);
        var inexistente = await Marcar().ExecutarAsync(new MarcarLidaComando(Ana, Guid.CreateVersion7().ToString()), Ct);

        Assert.All(new[] { outro, inexistente }, r =>
        {
            Assert.False(r.Sucesso);
            Assert.Equal(ErrosNotificacoes.CodigoNaoEncontrada, Assert.Single(r.Erros).Codigo);
            Assert.Equal(TipoErro.NaoEncontrado, r.Erros[0].Tipo);
        });
        Assert.Null(deBruno.LidaEm);
        Assert.Equal(0, _caixa.Salvamentos);
    }

    [Fact]
    public async Task Marcar_ForaDaRetencao_NaoEncontrada()
    {
        var antiga = Gravar(Ana, Agora.AddDays(-91));

        var resultado = await Marcar().ExecutarAsync(new MarcarLidaComando(Ana, antiga.Id.Valor.ToString()), Ct);

        Assert.Equal(ErrosNotificacoes.CodigoNaoEncontrada, Assert.Single(resultado.Erros).Codigo);
    }

    [Fact]
    public async Task MarcarTodas_RepassaUsuarioAgoraECorte()
    {
        _caixa.NaoLidas = 4;

        var marcadas = await new MarcarTodasLidas(_caixa, _opcoes, _relogio).ExecutarAsync(Ana, Ct);

        Assert.Equal(4, marcadas);
        Assert.Equal((Ana, Agora, Agora.AddDays(-90)), _caixa.UltimaMarcacaoGeral);
    }

    // Localização das faturas da página (specs/029-notificacoes-frontend, research R2; T005).

    private NotificacaoCliente GravarFatura(UsuarioId usuario, Guid faturaId, DateTimeOffset criadoEm)
    {
        var n = NotificacaoCliente.FaturaFechada(EventoId.De(Guid.CreateVersion7()), usuario, faturaId, "7899", new DateOnly(2026, 12, 1), 299.90m, new DateOnly(2026, 12, 17), criadoEm);
        _caixa.Todas.Add(n);
        return n;
    }

    private NotificacaoCliente GravarTransferencia(UsuarioId usuario, DateTimeOffset criadoEm)
    {
        var n = NotificacaoCliente.TransferenciaRecebida(EventoId.De(Guid.CreateVersion7()), usuario, Guid.CreateVersion7(), 50m, "Bruno Lima", criadoEm);
        _caixa.Todas.Add(n);
        return n;
    }

    [Fact]
    public async Task Listar_ComFaturas_LocalizaUmaVezSoComOsIdsDeFatura()
    {
        var (fatura1, fatura2) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        GravarTransferencia(Ana, Agora.AddHours(-1));
        Gravar(Ana, Agora.AddHours(-2));
        GravarFatura(Ana, fatura1, Agora.AddHours(-3));
        GravarFatura(Ana, fatura2, Agora.AddHours(-4));
        _cartoes.Localizacoes[new ReferenciaFatura(fatura1)] = new LocalizacaoFatura(new ReferenciaFatura(fatura1), "2026-12", 1);
        _cartoes.Localizacoes[new ReferenciaFatura(fatura2)] = new LocalizacaoFatura(new ReferenciaFatura(fatura2), "2026-12", 2);

        var resultado = await Listar().ExecutarAsync(new ListarNotificacoesConsulta(Ana, null, null, null), Ct);

        var chamada = Assert.Single(_cartoes.Chamadas);
        Assert.Equal(Ana, chamada.Titular);
        Assert.Equal(new[] { fatura1, fatura2 }.Order(), chamada.Faturas.Select(f => f.Valor).Order());
        var itens = resultado.Valor.Itens;
        Assert.Equal(4, itens.Count);
        Assert.All(itens.Where(i => i.Notificacao.RecursoTipo != NotificacaoCliente.RecursoFatura), i => Assert.Null(i.Fatura));
        Assert.Equal(("2026-12", 1), (itens.Single(i => i.Notificacao.RecursoId.Valor == fatura1).Fatura!.Competencia, itens.Single(i => i.Notificacao.RecursoId.Valor == fatura1).Fatura!.Sequencia));
        Assert.Equal(2, itens.Single(i => i.Notificacao.RecursoId.Valor == fatura2).Fatura!.Sequencia);
    }

    [Fact]
    public async Task Listar_SemFatura_NaoConsultaCartoes()
    {
        GravarTransferencia(Ana, Agora.AddHours(-1));

        var resultado = await Listar().ExecutarAsync(new ListarNotificacoesConsulta(Ana, null, null, null), Ct);

        Assert.Single(resultado.Valor.Itens);
        Assert.Empty(_cartoes.Chamadas);
    }

    [Fact]
    public async Task Listar_FaturaNaoLocalizada_SemLocalizacao()
    {
        GravarFatura(Ana, Guid.CreateVersion7(), Agora.AddHours(-1));

        var resultado = await Listar().ExecutarAsync(new ListarNotificacoesConsulta(Ana, null, null, null), Ct);

        Assert.Null(Assert.Single(resultado.Valor.Itens).Fatura);
    }

    [Fact]
    public async Task Marcar_NotificacaoDeFatura_DevolveALocalizacao()
    {
        var faturaId = Guid.CreateVersion7();
        var n = GravarFatura(Ana, faturaId, Agora.AddDays(-1));
        _cartoes.Localizacoes[new ReferenciaFatura(faturaId)] = new LocalizacaoFatura(new ReferenciaFatura(faturaId), "2026-12", 1);

        var resultado = await Marcar().ExecutarAsync(new MarcarLidaComando(Ana, n.Id.Valor.ToString()), Ct);

        Assert.Equal(new LocalizacaoFatura(new ReferenciaFatura(faturaId), "2026-12", 1), resultado.Valor.Fatura);
        Assert.Equal(Ana, Assert.Single(_cartoes.Chamadas).Titular);
    }

    [Fact]
    public void Erros_TemTitulo() =>
        Assert.Equal("Notificação não encontrada", ErrosNotificacoes.Titulos.Obter(ErrosNotificacoes.CodigoNaoEncontrada));

    /// <summary>Caixa em memória com o mesmo filtro de usuário e retenção da implementação real.</summary>
    private sealed class CaixaEmMemoria : ICaixaNotificacoes
    {
        public List<NotificacaoCliente> Todas { get; } = [];

        public int NaoLidas { get; set; }

        public int Salvamentos { get; private set; }

        public (UsuarioId, bool, DateTimeOffset, int, int)? UltimaListagem { get; private set; }

        public (UsuarioId, DateTimeOffset)? UltimaContagem { get; private set; }

        public (UsuarioId, DateTimeOffset, DateTimeOffset)? UltimaMarcacaoGeral { get; private set; }

        public Task<PaginaNotificacoes> ListarAsync(UsuarioId usuario, bool somenteNaoLidas, DateTimeOffset corte, int deslocamento, int quantidade, CancellationToken cancellationToken)
        {
            UltimaListagem = (usuario, somenteNaoLidas, corte, deslocamento, quantidade);
            var doUsuario = Todas.Where(n => n.UsuarioId == usuario && n.CriadoEm >= corte && (!somenteNaoLidas || n.LidaEm is null)).OrderByDescending(n => n.CriadoEm).ToList();
            return Task.FromResult(new PaginaNotificacoes([.. doUsuario.Skip(deslocamento).Take(quantidade)], doUsuario.Count));
        }

        public Task<int> ContarNaoLidasAsync(UsuarioId usuario, DateTimeOffset corte, CancellationToken cancellationToken)
        {
            UltimaContagem = (usuario, corte);
            return Task.FromResult(NaoLidas);
        }

        public Task<NotificacaoCliente?> ObterDoUsuarioAsync(NotificacaoClienteId id, UsuarioId usuario, DateTimeOffset corte, CancellationToken cancellationToken) =>
            Task.FromResult(Todas.SingleOrDefault(n => n.Id == id && n.UsuarioId == usuario && n.CriadoEm >= corte));

        public Task SalvarAsync(CancellationToken cancellationToken)
        {
            Salvamentos++;
            return Task.CompletedTask;
        }

        public Task<int> MarcarTodasLidasAsync(UsuarioId usuario, DateTimeOffset agora, DateTimeOffset corte, CancellationToken cancellationToken)
        {
            UltimaMarcacaoGeral = (usuario, agora, corte);
            return Task.FromResult(NaoLidas);
        }
    }

    /// <summary>Cartões só com a localização das faturas; registra cada chamada.</summary>
    private sealed class CartoesFalsos : IConsultasCartoes
    {
        public Dictionary<ReferenciaFatura, LocalizacaoFatura> Localizacoes { get; } = [];

        public List<(UsuarioId Titular, IReadOnlyCollection<ReferenciaFatura> Faturas)> Chamadas { get; } = [];

        public BandeiraResposta? ObterBandeira(string codigo) => throw new NotSupportedException();

        public Task<bool> PossuiCartaoAtivoAsync(UsuarioId usuarioId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<ReferenciaFatura, LocalizacaoFatura>> LocalizarFaturasAsync(
            UsuarioId titular, IReadOnlyCollection<ReferenciaFatura> faturas, CancellationToken cancellationToken)
        {
            Chamadas.Add((titular, [.. faturas]));
            return Task.FromResult<IReadOnlyDictionary<ReferenciaFatura, LocalizacaoFatura>>(
                faturas.Where(Localizacoes.ContainsKey).ToDictionary(f => f, f => Localizacoes[f]));
        }
    }
}
