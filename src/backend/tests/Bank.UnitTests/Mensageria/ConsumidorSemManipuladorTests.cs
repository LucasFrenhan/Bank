using Bank.SharedKernel.Mensageria.Transporte;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Infrastructure.Mensageria;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bank.UnitTests.Mensageria;

/// <summary>
/// Partida dos consumidores de eventos (specs/023-modulo-notificacoes, research R4; specs/024-remover-nucleo-antigo,
/// research R4; contracts/assinatura-de-eventos.md, "Garantias na partida do Worker"): assinatura e manipulador keyed
/// precisam formar pares, sem nome de consumidor nem fila repetidos. A falha acontece antes de qualquer acesso ao
/// broker, para o Worker não consumir mensagens para o vazio.
/// </summary>
public class ConsumidorSemManipuladorTests
{
    private static readonly AssinaturaDeEventos Transferencias =
        new("notificacoes-transferencias", "notificacoes.transferencias.fila", "transferencia.concluida", ComFilasEspera: true);

    private static readonly AssinaturaDeEventos Cobrancas =
        new("notificacoes-cobrancas", "notificacoes.cobrancas.fila", "cobranca.paga", ComFilasEspera: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AssinaturaSemManipulador_NaoParte()
    {
        var servicos = Servicos();
        servicos.AddSingleton(Transferencias);

        await AssertNaoParteAsync(servicos, "notificacoes-transferencias");
    }

    [Fact]
    public async Task ManipuladorSemAssinatura_NaoParte()
    {
        var servicos = Servicos();
        servicos.AddEntradaDeEventos<ManipuladorFalso>(Transferencias);
        servicos.AddKeyedScoped<IManipuladorDeEventos, ManipuladorFalso>("notificacoes-cobrancas");

        await AssertNaoParteAsync(servicos, "notificacoes-cobrancas");
    }

    [Fact]
    public async Task NomeDeConsumidorRepetido_NaoParte()
    {
        var servicos = Servicos();
        servicos.AddEntradaDeEventos<ManipuladorFalso>(Transferencias);
        servicos.AddSingleton(Transferencias with { Fila = "outra.fila" });

        await AssertNaoParteAsync(servicos, "notificacoes-transferencias");
    }

    [Fact]
    public async Task FilaRepetida_NaoParte()
    {
        var servicos = Servicos();
        servicos.AddEntradaDeEventos<ManipuladorFalso>(Transferencias);
        servicos.AddEntradaDeEventos<ManipuladorFalso>(Cobrancas with { Fila = Transferencias.Fila });

        await AssertNaoParteAsync(servicos, "notificacoes-cobrancas");
    }

    [Fact]
    public async Task ParesCompletos_PartemERegistramOsConsumidores()
    {
        var servicos = Servicos();
        servicos.AddEntradaDeEventos<ManipuladorFalso>(Transferencias);
        servicos.AddEntradaDeEventos<ManipuladorFalso>(Cobrancas);
        await using var provedor = Construir(servicos);
        var consumidores = ActivatorUtilities.CreateInstance<ConsumidoresDeEventos>(provedor);

        await consumidores.StartAsync(Ct);
        await consumidores.StopAsync(Ct);

        Assert.Equal(
            ["notificacoes-cobrancas", "notificacoes-transferencias"],
            provedor.GetRequiredService<EstadoMensageria>().Consumidores.Keys.Order(StringComparer.Ordinal));
    }

    private static async Task AssertNaoParteAsync(ServiceCollection servicos, string consumidor)
    {
        await using var provedor = Construir(servicos);
        var consumidores = ActivatorUtilities.CreateInstance<ConsumidoresDeEventos>(provedor);

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() => consumidores.StartAsync(Ct));

        Assert.Contains(consumidor, excecao.Message, StringComparison.Ordinal);
        Assert.Empty(provedor.GetRequiredService<EstadoMensageria>().Consumidores);
    }

    /// <summary>Tudo o que os consumidores recebem, com um broker inexistente: abrir conexão daria outro erro.</summary>
    private static ServiceCollection Servicos()
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddMetrics();
        servicos.AddSingleton(Options.Create(new MensageriaOptions { Host = "broker-inexistente.invalid", IntervalosNovaTentativaMs = [1000] }));
        servicos.AddSingleton(TimeProvider.System);
        servicos.AddSingleton<TelemetriaMensageria>();
        servicos.AddSingleton<ConexaoRabbitMq>();
        servicos.AddSingleton<EstadoMensageria>();
        servicos.AddSingleton(new ServicosRegistrados(servicos));
        return servicos;
    }

    private static ServiceProvider Construir(ServiceCollection servicos) =>
        servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

    private sealed class ManipuladorFalso : IManipuladorDeEventos
    {
        public string TipoEvento => "teste.ocorrido";

        public LeituraDeEvento Ler(MensagemDeEvento mensagem) => LeituraDeEvento.Invalida("não usado");

        public Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
