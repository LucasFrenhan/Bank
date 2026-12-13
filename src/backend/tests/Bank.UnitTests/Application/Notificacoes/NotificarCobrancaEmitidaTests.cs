using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Notificacoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;
using Bank.UnitTests.Application.Cartoes;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Notificacoes;

/// <summary>Notificação de nova cobrança direcionada (specs/028-notificacoes-clientes, US5; FR-027; T059).</summary>
public sealed class NotificarCobrancaEmitidaTests : IDisposable
{
    private readonly MetricasCapturadasBase _metricas = new(f => new MetricasNotificacoes(f));
    private readonly IdentidadeQueConheceTodos _identidade = new();
    private readonly NotificacoesClienteEmMemoria _cliente = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _metricas.Dispose();

    private NotificarCobrancaEmitida CasoDeUso() => new(
        new NotificacoesAoCliente(_cliente, (MetricasNotificacoes)_metricas.Instancia, new LoggerCapturado<NotificacoesAoCliente>()),
        _identidade, new RelogioFixo(CartoesDeTeste.Agora));

    private static NotificacaoCobrancaEmitida Notificacao(bool direcionada = true) => new(
        EventoId.De(Guid.CreateVersion7()), CobrancaId.De(Guid.CreateVersion7()), UsuarioId.De(Guid.CreateVersion7()), "Loja Exemplo Ltda",
        direcionada ? UsuarioId.De(Guid.CreateVersion7()) : null, 250m);

    [Fact]
    public async Task ComDestinatario_GravaNovaCobranca_ComLojaEValor()
    {
        var notificacao = Notificacao();

        await CasoDeUso().NotificarAsync(notificacao, Ct);

        var gravada = Assert.Single(_cliente.Gravadas);
        Assert.Equal((TipoNotificacaoCliente.NovaCobranca, notificacao.DestinatarioUsuarioId!.Value), (gravada.Tipo, gravada.UsuarioId));
        Assert.Equal(("Nova cobrança", "Loja Exemplo Ltda enviou uma cobrança de R$ 250,00 para você aprovar."), (gravada.Titulo, gravada.Mensagem));
        Assert.Equal((NotificacaoCliente.RecursoCobranca, notificacao.CobrancaId.Valor), (gravada.RecursoTipo, gravada.RecursoId.Valor));
        Assert.Contains(_metricas.Medicoes, m => m.Nome == "bank.notificacoes.cliente.criadas" && (string?)m.Tags["tipo"] == "NovaCobranca");
    }

    [Fact]
    public async Task SemDestinatario_NaoGrava_EContaSemDestinatario()
    {
        await CasoDeUso().NotificarAsync(Notificacao(direcionada: false), Ct);

        Assert.Empty(_cliente.Gravadas);
        Assert.Equal(0, _cliente.ChamadasAdicionar);
        Assert.Equal(["sem-destinatario"], _metricas.Medicoes.Where(m => m.Nome == "bank.notificacoes.cliente.ignoradas").Select(m => m.Tags["motivo"]));
    }

    [Fact]
    public async Task Reentrega_NaoGrava_EContaReentrega()
    {
        var notificacao = Notificacao();
        await CasoDeUso().NotificarAsync(notificacao, Ct);

        await CasoDeUso().NotificarAsync(notificacao, Ct);

        Assert.Equal((1, 1), (_cliente.Gravadas.Count, _cliente.ChamadasAdicionar));
        Assert.Equal(["reentrega"], _metricas.Medicoes.Where(m => m.Nome == "bank.notificacoes.cliente.ignoradas").Select(m => m.Tags["motivo"]));
    }

    [Fact]
    public async Task DestinatarioInexistenteEmIdentidade_Falha_SemGravar()
    {
        var notificacao = Notificacao();
        _identidade.Ausentes.Add(notificacao.DestinatarioUsuarioId!.Value);

        await Assert.ThrowsAsync<InvalidOperationException>(() => CasoDeUso().NotificarAsync(notificacao, Ct));
        Assert.Empty(_cliente.Gravadas);
    }
}
