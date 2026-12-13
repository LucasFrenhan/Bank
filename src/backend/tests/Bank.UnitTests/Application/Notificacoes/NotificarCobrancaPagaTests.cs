using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Notificacoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;
using Bank.UnitTests.Application.Cartoes;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Notificacoes;

/// <summary>Notificações de cobrança paga (specs/014-cartao-credito-cobrancas, US7; FR-035).</summary>
public sealed class NotificarCobrancaPagaTests : IDisposable
{
    private readonly MetricasCapturadasBase _metricas = new(f => new MetricasNotificacoes(f));
    private readonly LoggerCapturado<NotificarCobrancaPaga> _logger = new();
    private readonly NotificacoesAuditoriaEmMemoria _notificacoes = new();
    private readonly IdentidadeQueConheceTodos _identidade = new();
    private readonly NotificacoesClienteEmMemoria _cliente = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _metricas.Dispose();

    private NotificarCobrancaPaga CasoDeUso() =>
        new((MetricasNotificacoes)_metricas.Instancia, _notificacoes,
            new NotificacoesAoCliente(_cliente, (MetricasNotificacoes)_metricas.Instancia, new LoggerCapturado<NotificacoesAoCliente>()),
            _identidade, new RelogioFixo(CartoesDeTeste.Agora), _logger);

    private static NotificacaoCobranca Notificacao(string? lojista = "Cafeteria Ltda") => new(
        EventoId.De(Guid.CreateVersion7()), CobrancaId.De(Guid.CreateVersion7()), UsuarioId.De(Guid.CreateVersion7()), UsuarioId.De(Guid.CreateVersion7()), 1299.90m, lojista);

    [Theory]
    [InlineData("Cafeteria Ltda", "Você pagou R$ 1.299,90 para Cafeteria Ltda no cartão de crédito.")]
    [InlineData(null, "Você pagou R$ 1.299,90 no cartão de crédito.")]
    [InlineData("  ", "Você pagou R$ 1.299,90 no cartão de crédito.")]
    public async Task Grava_ComprovanteEAviso(string? lojista, string texto)
    {
        var notificacao = Notificacao(lojista);

        await CasoDeUso().NotificarAsync(notificacao, Ct);

        var pagador = Assert.Single(_notificacoes.Gravadas, n => n.Tipo == TipoNotificacao.ComprovanteCobranca);
        Assert.Equal((notificacao.PagadorUsuarioId, texto, notificacao.EventoId, CanalNotificacao.Simulado), (pagador.UsuarioDestinoId, pagador.Mensagem, pagador.EventoId, pagador.Canal));
        var aviso = Assert.Single(_notificacoes.Gravadas, n => n.Tipo == TipoNotificacao.CobrancaPaga);
        Assert.Equal((notificacao.LojistaUsuarioId, "A sua cobrança de R$ 1.299,90 foi paga."), (aviso.UsuarioDestinoId, aviso.Mensagem));
        Assert.Equal(["lojista", "pagador"], _metricas.Medicoes.Where(m => m.Nome == "bank.notificacoes.enviadas").Select(m => m.Tags["papel"]).Order(StringComparer.Ordinal));
        Assert.Equal(2, _logger.Registros.Count);
        Assert.All(_logger.Registros, r => Assert.DoesNotContain("Cafeteria", r.Mensagem, StringComparison.Ordinal));
    }

    [Fact]
    public async Task EventoRepetido_NadaNovo()
    {
        var notificacao = Notificacao();
        await CasoDeUso().NotificarAsync(notificacao, Ct);

        await CasoDeUso().NotificarAsync(notificacao, Ct);

        Assert.Equal((2, 1), (_notificacoes.Gravadas.Count, _notificacoes.ChamadasAdicionar));
        Assert.Equal((1, 1), (_cliente.Gravadas.Count, _cliente.ChamadasAdicionar));
        Assert.Equal(["reentrega"], _metricas.Medicoes.Where(m => m.Nome == "bank.notificacoes.cliente.ignoradas").Select(m => m.Tags["motivo"]));
    }

    /// <summary>specs/028-notificacoes-clientes, US3 (FR-008).</summary>
    [Fact]
    public async Task GravaPagamentoCobrancaAprovadoSoParaOLojista()
    {
        var notificacao = Notificacao();

        await CasoDeUso().NotificarAsync(notificacao, Ct);

        var cliente = Assert.Single(_cliente.Gravadas);
        Assert.Equal((TipoNotificacaoCliente.PagamentoCobrancaAprovado, notificacao.LojistaUsuarioId), (cliente.Tipo, cliente.UsuarioId));
        Assert.Equal(("Pagamento de cobrança aprovado", "A sua cobrança de R$ 1.299,90 foi paga."), (cliente.Titulo, cliente.Mensagem));
        Assert.Equal((NotificacaoCliente.RecursoCobranca, notificacao.CobrancaId.Valor), (cliente.RecursoTipo, cliente.RecursoId.Valor));
        Assert.DoesNotContain(_cliente.Gravadas, n => n.UsuarioId == notificacao.PagadorUsuarioId);
    }

    [Fact]
    public async Task AuditoriaJaExiste_GravaSoADoCliente()
    {
        var notificacao = Notificacao();
        await CasoDeUso().NotificarAsync(notificacao, Ct);
        _cliente.Gravadas.Clear();

        await CasoDeUso().NotificarAsync(notificacao, Ct);

        Assert.Single(_cliente.Gravadas);
        Assert.Equal(1, _notificacoes.ChamadasAdicionar);
    }

    [Fact]
    public async Task ClienteJaExiste_GravaSoAAuditoria()
    {
        var notificacao = Notificacao();
        await CasoDeUso().NotificarAsync(notificacao, Ct);
        _notificacoes.Gravadas.Clear();

        await CasoDeUso().NotificarAsync(notificacao, Ct);

        Assert.Equal(2, _notificacoes.Gravadas.Count);
        Assert.Equal(1, _cliente.ChamadasAdicionar);
    }

    [Fact]
    public async Task LojistaInexistente_FalhaSemGravar()
    {
        var notificacao = Notificacao();
        _identidade.Ausentes.Add(notificacao.LojistaUsuarioId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => CasoDeUso().NotificarAsync(notificacao, Ct));
        Assert.Empty(_notificacoes.Gravadas);
        Assert.Empty(_cliente.Gravadas);
    }
}
