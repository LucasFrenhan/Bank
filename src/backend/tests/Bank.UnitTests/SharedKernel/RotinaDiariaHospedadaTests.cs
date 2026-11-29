using System.Globalization;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel.Infrastructure.Hospedagem;
using Bank.UnitTests.Application;
using Bank.UnitTests.Application.Cartoes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bank.UnitTests.SharedKernel;

/// <summary>
/// Base das rotinas diárias do Worker (specs/021-modulo-cartoes, US3, FR-014a; research R10): agendamento até a
/// próxima 00:00 de Brasília, rotina desligada, falha registrada sem parar o laço e rotinas independentes.
/// </summary>
public sealed class RotinaDiariaHospedadaTests : IDisposable
{
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(10);

    private readonly ServiceProvider _servicos = new ServiceCollection().BuildServiceProvider();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _servicos.Dispose();

    [Theory]
    [InlineData("2026-11-24T12:00:00Z", 60)]
    [InlineData("2026-11-25T02:59:30Z", 30)] // 23:59:30 de Brasília
    [InlineData("2026-11-25T03:00:00Z", 60)]
    public void EsperaAteAProximaRodada_IntervaloOuAMeiaNoiteDeBrasilia(string agora, int segundos)
    {
        using var rotina = Criar(new RotinaDiariaOptions(), _ => Task.CompletedTask);

        Assert.Equal(TimeSpan.FromSeconds(segundos), rotina.EsperaAteAProximaRodada(DateTimeOffset.Parse(agora, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task Desabilitada_TerminaSemExecutarRodada()
    {
        using var rotina = Criar(new RotinaDiariaOptions { Habilitado = false }, _ => Task.CompletedTask);

        await rotina.StartAsync(Ct);
        await rotina.ExecuteTask!.WaitAsync(Limite, Ct);

        Assert.Equal(0, rotina.Rodadas);
    }

    [Fact]
    public async Task FalhaNaRodada_EhRegistrada_EOLacoContinua()
    {
        using var rotina = Criar(new RotinaDiariaOptions { IntervaloSegundos = 1 }, _ => throw new InvalidOperationException("Falha de teste."));

        await rotina.StartAsync(Ct);
        await rotina.AguardarRodadasAsync(2);
        await rotina.StopAsync(Ct);

        Assert.True(rotina.Falhas.Count >= 2);
        Assert.All(rotina.Falhas, f => Assert.Equal("Falha de teste.", f.Message));
    }

    [Fact]
    public async Task DuasRotinas_UmaFalhandoEOutraPresa_NaoDependemUmaDaOutra()
    {
        var opcoes = new RotinaDiariaOptions { IntervaloSegundos = 1 };
        using var presa = Criar(opcoes, ct => Task.Delay(Timeout.InfiniteTimeSpan, ct));
        using var comFalha = Criar(opcoes, _ => throw new InvalidOperationException("Falha de teste."));
        using var normal = Criar(opcoes, _ => Task.CompletedTask);

        await presa.StartAsync(Ct);
        await comFalha.StartAsync(Ct);
        await normal.StartAsync(Ct);
        await normal.AguardarRodadasAsync(2);

        Assert.Equal(1, presa.Rodadas);
        Assert.NotEmpty(comFalha.Falhas);
        Assert.Empty(normal.Falhas);

        await Task.WhenAll(presa.StopAsync(Ct), comFalha.StopAsync(Ct), normal.StopAsync(Ct));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void Validador_IntervaloMinimoDeUmSegundo(int segundos, bool valido)
    {
        var resultado = new ValidadorRotinaDiariaOptions().Validate(null, new RotinaDiariaOptions { IntervaloSegundos = segundos });

        Assert.Equal(valido, resultado.Succeeded);
        if (!valido)
        {
            Assert.Equal("ProcessamentoDiario:IntervaloSegundos deve ser de pelo menos 1 segundo.", resultado.FailureMessage);
        }
    }

    private RotinaDeTeste Criar(RotinaDiariaOptions opcoes, Func<CancellationToken, Task> rodada) =>
        new(_servicos.GetRequiredService<IServiceScopeFactory>(), Options.Create(opcoes), rodada);

    private sealed class RotinaDeTeste(IServiceScopeFactory scopeFactory, IOptions<RotinaDiariaOptions> opcoes, Func<CancellationToken, Task> rodada)
        : RotinaDiariaHospedada(scopeFactory, opcoes, new CalendarioBrasilia(), new RelogioDeTeste(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero)))
    {
        private int _rodadas;

        public int Rodadas => Volatile.Read(ref _rodadas);

        public List<Exception> Falhas { get; } = [];

        public async Task AguardarRodadasAsync(int quantidade)
        {
            var limite = DateTimeOffset.UtcNow + Limite;
            while (Rodadas < quantidade)
            {
                Assert.True(DateTimeOffset.UtcNow < limite, $"A rotina fez {Rodadas} de {quantidade} rodada(s).");
                await Task.Delay(50, Ct);
            }
        }

        protected override Task ExecutarRodadaAsync(IServiceProvider servicos, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _rodadas);
            return rodada(cancellationToken);
        }

        protected override void RegistrarFalha(Exception excecao)
        {
            lock (Falhas)
            {
                Falhas.Add(excecao);
            }
        }
    }
}
