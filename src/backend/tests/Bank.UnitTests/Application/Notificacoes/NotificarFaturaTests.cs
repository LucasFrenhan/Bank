using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Notificacoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;
using Bank.UnitTests.Application.Cartoes;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Notificacoes;

/// <summary>
/// Notificações de fatura fechada e de vencimento próximo (specs/028-notificacoes-clientes, US4; FR-009 a FR-011; T039):
/// tudo vem do evento, só para o titular, uma vez por evento.
/// </summary>
public sealed class NotificarFaturaTests : IDisposable
{
    private readonly MetricasCapturadasBase _metricas = new(f => new MetricasNotificacoes(f));
    private readonly IdentidadeQueConheceTodos _identidade = new();
    private readonly NotificacoesClienteEmMemoria _cliente = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _metricas.Dispose();

    private NotificacoesAoCliente AoCliente() =>
        new(_cliente, (MetricasNotificacoes)_metricas.Instancia, new LoggerCapturado<NotificacoesAoCliente>());

    private Task NotificarAsync(TipoNotificacaoCliente tipo, NotificacaoFatura notificacao) => tipo == TipoNotificacaoCliente.FaturaFechada
        ? new NotificarFaturaLiberada(AoCliente(), _identidade, new RelogioFixo(CartoesDeTeste.Agora)).NotificarAsync(notificacao, Ct)
        : new NotificarFaturaAVencer(AoCliente(), _identidade, new RelogioFixo(CartoesDeTeste.Agora)).NotificarAsync(notificacao, Ct);

    // O tipo é interno ao módulo: as teorias recebem só se é a fatura fechada.
    private static TipoNotificacaoCliente Tipo(bool fechada) => fechada ? TipoNotificacaoCliente.FaturaFechada : TipoNotificacaoCliente.FaturaAVencer;

    private static NotificacaoFatura Notificacao() => new(
        EventoId.De(Guid.CreateVersion7()), RecursoNotificacaoId.De(Guid.CreateVersion7()), UsuarioId.De(Guid.CreateVersion7()), "1234",
        new DateOnly(2026, 12, 1), 1234.56m, new DateOnly(2027, 1, 11));

    [Theory]
    [InlineData(true, "Fatura fechada",
        "A fatura de dezembro do cartão final 1234 fechou em R$ 1.234,56, com vencimento em 11/01/2027.")]
    [InlineData(false, "Fatura perto do vencimento",
        "A fatura do cartão final 1234, de R$ 1.234,56, vence em 11/01/2027.")]
    public async Task GravaParaOTitular_ComOsDadosDoEvento(bool fechada, string titulo, string mensagem)
    {
        var tipo = Tipo(fechada);
        var notificacao = Notificacao();

        await NotificarAsync(tipo, notificacao);

        var gravada = Assert.Single(_cliente.Gravadas);
        Assert.Equal((tipo, notificacao.TitularUsuarioId, notificacao.EventoId), (gravada.Tipo, gravada.UsuarioId, gravada.EventoId));
        Assert.Equal((titulo, mensagem), (gravada.Titulo, gravada.Mensagem));
        Assert.Equal((NotificacaoCliente.RecursoFatura, notificacao.FaturaId), (gravada.RecursoTipo, gravada.RecursoId));
        Assert.Equal(CartoesDeTeste.Agora, gravada.CriadoEm);
        Assert.Contains(_metricas.Medicoes, m => m.Nome == "bank.notificacoes.cliente.criadas" && (string?)m.Tags["tipo"] == tipo.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EventoRepetido_NadaNovo(bool fechada)
    {
        var tipo = Tipo(fechada);
        var notificacao = Notificacao();
        await NotificarAsync(tipo, notificacao);

        await NotificarAsync(tipo, notificacao);

        Assert.Equal((1, 1), (_cliente.Gravadas.Count, _cliente.ChamadasAdicionar));
        Assert.Equal(["reentrega"], _metricas.Medicoes.Where(m => m.Nome == "bank.notificacoes.cliente.ignoradas").Select(m => m.Tags["motivo"]));
    }

    [Fact]
    public async Task MesmaFatura_FechadaELembrete_DuasNotificacoes()
    {
        var notificacao = Notificacao();

        await NotificarAsync(TipoNotificacaoCliente.FaturaFechada, notificacao);
        await NotificarAsync(TipoNotificacaoCliente.FaturaAVencer, notificacao with { EventoId = EventoId.De(Guid.CreateVersion7()) });

        Assert.Equal(
            [TipoNotificacaoCliente.FaturaFechada, TipoNotificacaoCliente.FaturaAVencer],
            _cliente.Gravadas.Select(n => n.Tipo));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TitularAusenteEmIdentidade_Falha_SemGravar(bool fechada)
    {
        var tipo = Tipo(fechada);
        var notificacao = Notificacao();
        _identidade.Ausentes.Add(notificacao.TitularUsuarioId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => NotificarAsync(tipo, notificacao));
        Assert.Empty(_cliente.Gravadas);
    }
}
