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

/// <summary>Avisos do encerramento de cobrança sem pagamento (specs/030-cobrancas-recebidas, FR-021, FR-025, FR-028).</summary>
public sealed class NotificarEncerramentoCobrancaTests : IDisposable
{
    private readonly MetricasCapturadasBase _metricas = new(f => new MetricasNotificacoes(f));
    private readonly IdentidadeQueConheceTodos _identidade = new();
    private readonly NotificacoesClienteEmMemoria _cliente = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _metricas.Dispose();

    private NotificacoesAoCliente Caixa => new(_cliente, (MetricasNotificacoes)_metricas.Instancia, new LoggerCapturado<NotificacoesAoCliente>());

    private NotificarCobrancaRecusada Recusada() => new(Caixa, _identidade, new RelogioFixo(CartoesDeTeste.Agora));

    private static NotificacaoEncerramentoCobranca Notificacao(string contraparte = "Ana Souza") => new(
        EventoId.De(Guid.CreateVersion7()), CobrancaId.De(Guid.CreateVersion7()), UsuarioId.De(Guid.CreateVersion7()),
        UsuarioId.De(Guid.CreateVersion7()), contraparte, 250m);

    [Fact]
    public async Task Recusada_AvisaSoOLojista_UmaVez()
    {
        var notificacao = Notificacao();

        await Recusada().NotificarAsync(notificacao, Ct);
        await Recusada().NotificarAsync(notificacao, Ct);

        var gravada = Assert.Single(_cliente.Gravadas);
        Assert.Equal((TipoNotificacaoCliente.CobrancaRecusada, notificacao.LojistaUsuarioId), (gravada.Tipo, gravada.UsuarioId));
        Assert.Equal((NotificacaoCliente.RecursoCobranca, notificacao.CobrancaId.Valor), (gravada.RecursoTipo, gravada.RecursoId.Valor));
        Assert.Single(_metricas.Medicoes, m => m.Nome == "bank.notificacoes.cliente.ignoradas" && (string?)m.Tags["motivo"] == "reentrega");
    }

    [Fact]
    public async Task Recusada_LojistaInexistenteEmIdentidade_Falha_SemGravar()
    {
        var notificacao = Notificacao();
        _identidade.Ausentes.Add(notificacao.LojistaUsuarioId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Recusada().NotificarAsync(notificacao, Ct));
        Assert.Empty(_cliente.Gravadas);
    }
}
