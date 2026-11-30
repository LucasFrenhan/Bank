using System.Text;
using System.Text.Json.Nodes;
using Bank.SharedKernel.Mensageria.Transporte;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Notificacoes;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Infrastructure.Mensageria;
using Bank.Modulos.Transferencias.Contratos;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.UnitTests.Modulos.Notificacoes;

/// <summary>
/// Manipuladores de eventos de Notificações (specs/023-modulo-notificacoes, research R6 e R13): um por consumidor da
/// topologia, com o tipo de evento certo, a mesma leitura dos leitores e o efeito pelo notificador.
/// </summary>
public class ManipuladoresDeEventosTests
{
    private static readonly Guid EventoId = Guid.CreateVersion7();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void CadaAssinatura_TemUmManipuladorKeyed_EViceVersa()
    {
        var servicos = new ServiceCollection().AddModuloNotificacoesWorker(new ConfigurationBuilder().Build());

        var chaves = servicos
            .Where(d => d.IsKeyedService && d.ServiceType == typeof(IManipuladorDeEventos))
            .Select(d => (string)d.ServiceKey!)
            .Order(StringComparer.Ordinal);
        var consumidores = servicos
            .Where(d => d.ServiceType == typeof(AssinaturaDeEventos))
            .Select(d => ((AssinaturaDeEventos)d.ImplementationInstance!).NomeConsumidor)
            .Order(StringComparer.Ordinal);

        Assert.Equal(consumidores, chaves);
        Assert.All(
            servicos.Where(d => d.IsKeyedService && d.ServiceType == typeof(IManipuladorDeEventos)),
            d => Assert.Equal(ServiceLifetime.Scoped, d.Lifetime));
    }

    [Fact]
    public void ManipuladorDeCadaConsumidor_TemOTipoDoEvento()
    {
        var servicos = new ServiceCollection().AddModuloNotificacoesWorker(new ConfigurationBuilder().Build());
        servicos.AddScoped<INotificadorTransferencia, NotificadorTransferenciaFalso>();
        servicos.AddScoped<INotificadorCobranca, NotificadorCobrancaFalso>();
        using var provedor = servicos.BuildServiceProvider();
        using var escopo = provedor.CreateScope();

        Assert.Equal(
            TransferenciaConcluidaV1.Tipo,
            escopo.ServiceProvider.GetRequiredKeyedService<IManipuladorDeEventos>(AssinaturasNotificacoes.Transferencias.NomeConsumidor).TipoEvento);
        Assert.Equal(
            CobrancaPagaV1.Tipo,
            escopo.ServiceProvider.GetRequiredKeyedService<IManipuladorDeEventos>(AssinaturasNotificacoes.Cobrancas.NomeConsumidor).TipoEvento);
    }

    [Fact]
    public void Transferencia_LeituraInvalida_MesmoMotivoDoLeitor()
    {
        var mensagem = Mensagem("cobranca.paga", CorpoTransferencia());

        var leitura = new ManipuladorTransferenciaConcluida(new NotificadorTransferenciaFalso()).Ler(mensagem);
        var doLeitor = LeitorTransferenciaConcluida.Ler(mensagem);

        Assert.False(leitura.Valida);
        Assert.Equal(doLeitor.Erro, leitura.Erro);
        Assert.Equal(doLeitor.EventoId, leitura.EventoId);
    }

    [Fact]
    public async Task Transferencia_LeituraValida_ChamaONotificadorComOConteudoLido()
    {
        var notificador = new NotificadorTransferenciaFalso();
        var manipulador = new ManipuladorTransferenciaConcluida(notificador);

        var leitura = manipulador.Ler(Mensagem(TransferenciaConcluidaV1.Tipo, CorpoTransferencia()));
        await manipulador.ProcessarAsync(leitura, Ct);

        Assert.True(leitura.Valida);
        Assert.Equal(EventoId, leitura.EventoId);
        var notificada = Assert.Single(notificador.Recebidas);
        Assert.Same(leitura.Conteudo, notificada);
        Assert.Equal((EventoId, 150.75m), (notificada.EventoId.Valor, notificada.Valor));
    }

    [Fact]
    public void Cobranca_LeituraInvalida_MesmoMotivoDoLeitor()
    {
        var mensagem = Mensagem(CobrancaPagaV1.Tipo, "{ \"cartao\": 4000001234567899");

        var leitura = new ManipuladorCobrancaPaga(new NotificadorCobrancaFalso()).Ler(mensagem);
        var doLeitor = LeitorCobrancaPaga.Ler(mensagem);

        Assert.False(leitura.Valida);
        Assert.Equal(doLeitor.Erro, leitura.Erro);
        Assert.Equal(doLeitor.EventoId, leitura.EventoId);
    }

    [Fact]
    public async Task Cobranca_LeituraValida_ChamaONotificadorComOConteudoLido()
    {
        var notificador = new NotificadorCobrancaFalso();
        var manipulador = new ManipuladorCobrancaPaga(notificador);

        var leitura = manipulador.Ler(Mensagem(CobrancaPagaV1.Tipo, CorpoCobranca()));
        await manipulador.ProcessarAsync(leitura, Ct);

        Assert.True(leitura.Valida);
        var notificada = Assert.Single(notificador.Recebidas);
        Assert.Same(leitura.Conteudo, notificada);
        Assert.Equal((EventoId, 299.90m), (notificada.EventoId.Valor, notificada.Valor));
    }

    [Fact]
    public async Task Processar_LeituraDeOutroTipo_Lanca()
    {
        var manipulador = new ManipuladorCobrancaPaga(new NotificadorCobrancaFalso());

        await Assert.ThrowsAsync<ArgumentException>(() => manipulador.ProcessarAsync(LeituraDeEvento.Ok(EventoId, "texto"), Ct));
    }

    private static MensagemDeEvento Mensagem(string tipo, string corpo) =>
        new(tipo, EventoId.ToString(), 1, Encoding.UTF8.GetBytes(corpo));

    private static string CorpoTransferencia() => new JsonObject
    {
        ["eventoId"] = EventoId,
        ["versao"] = 1,
        ["transferenciaId"] = Guid.CreateVersion7(),
        ["pagadorUsuarioId"] = Guid.CreateVersion7(),
        ["recebedorUsuarioId"] = Guid.CreateVersion7(),
        ["valor"] = 150.75m,
        ["ocorridoEm"] = DateTimeOffset.UtcNow,
    }.ToJsonString();

    private static string CorpoCobranca() => new JsonObject
    {
        ["eventoId"] = EventoId,
        ["versao"] = 1,
        ["cobrancaId"] = Guid.CreateVersion7(),
        ["lojistaUsuarioId"] = Guid.CreateVersion7(),
        ["pagadorUsuarioId"] = Guid.CreateVersion7(),
        ["valor"] = 299.90m,
        ["ocorridoEm"] = DateTimeOffset.UtcNow,
    }.ToJsonString();

    private sealed class NotificadorTransferenciaFalso : INotificadorTransferencia
    {
        public List<NotificacaoTransferencia> Recebidas { get; } = [];

        public Task NotificarAsync(NotificacaoTransferencia notificacao, CancellationToken cancellationToken)
        {
            Recebidas.Add(notificacao);
            return Task.CompletedTask;
        }
    }

    private sealed class NotificadorCobrancaFalso : INotificadorCobranca
    {
        public List<NotificacaoCobranca> Recebidas { get; } = [];

        public Task NotificarAsync(NotificacaoCobranca notificacao, CancellationToken cancellationToken)
        {
            Recebidas.Add(notificacao);
            return Task.CompletedTask;
        }
    }
}
