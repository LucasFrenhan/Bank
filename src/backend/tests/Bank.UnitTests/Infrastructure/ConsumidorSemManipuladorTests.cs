using Bank.Infrastructure.Mensageria;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bank.UnitTests.Infrastructure;

/// <summary>
/// Partida de um consumidor sem manipulador registrado para o seu nome (specs/023-modulo-notificacoes, research R4):
/// falha antes de qualquer acesso ao broker, para o Worker não consumir mensagens para o vazio.
/// </summary>
public class ConsumidorSemManipuladorTests
{
    [Fact]
    public async Task Transferencias_SemManipulador_NaoParte()
    {
        await using var servicos = Servicos();
        var consumidor = ActivatorUtilities.CreateInstance<ConsumidorNotificacoesTransferencia>(servicos);

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() => consumidor.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains("notificacoes-transferencias", excecao.Message, StringComparison.Ordinal);
        Assert.Empty(servicos.GetRequiredService<EstadoMensageria>().Consumidores);
    }

    [Fact]
    public async Task Cobrancas_SemManipulador_NaoParte()
    {
        await using var servicos = Servicos();
        var consumidor = ActivatorUtilities.CreateInstance<ConsumidorNotificacoesCobranca>(servicos);

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() => consumidor.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains("notificacoes-cobrancas", excecao.Message, StringComparison.Ordinal);
        Assert.Empty(servicos.GetRequiredService<EstadoMensageria>().Consumidores);
    }

    /// <summary>Tudo o que o consumidor recebe, com um broker inexistente: abrir conexão daria outro erro.</summary>
    private static ServiceProvider Servicos()
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddMetrics();
        servicos.AddSingleton(Options.Create(new MensageriaOptions { Host = "broker-inexistente.invalid", IntervalosNovaTentativaMs = [1000] }));
        servicos.AddSingleton(TimeProvider.System);
        servicos.AddSingleton<TelemetriaMensageria>();
        servicos.AddSingleton<ConexaoRabbitMq>();
        servicos.AddSingleton<EstadoMensageria>();
        return servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}
