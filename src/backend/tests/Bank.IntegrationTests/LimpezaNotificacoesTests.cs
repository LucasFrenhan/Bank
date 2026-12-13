using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Notificacoes.Application.Retencao;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Notificacoes.Infrastructure.Persistencia;
using Bank.Modulos.Notificacoes.Infrastructure.Retencao;
using Bank.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Diagnostics.Metrics;

namespace Bank.IntegrationTests;

/// <summary>Retenção de 90 dias da caixa de notificações (specs/028-notificacoes-clientes, FR-022; research R11; T071).</summary>
public class LimpezaNotificacoesTests(BankApiFactory factory) : IClassFixture<BankApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Agora = new(2033, 3, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly ServiceProvider _metricas = new ServiceCollection().AddMetrics().BuildServiceProvider();

    public void Dispose()
    {
        _metricas.Dispose();
        GC.SuppressFinalize(this);
    }

    private LimpezaNotificacoes Limpeza(NotificacoesDbContext contexto) => new(
        contexto, Options.Create(new NotificacoesOptions()), new RelogioAjustavel { Agora = Agora },
        new MetricasNotificacoes(_metricas.GetRequiredService<IMeterFactory>()), NullLogger<LimpezaNotificacoes>.Instance);

    private async Task<UsuarioId> CriarAsync(int quantidade, TimeSpan idade)
    {
        var usuario = UsuarioId.De(Guid.CreateVersion7());
        var criadaEm = Agora - idade;
        await using var contexto = factory.CriarContextoNotificacoes();
        contexto.NotificacoesCliente.AddRange(Enumerable.Range(0, quantidade).Select(_ =>
            NotificacaoCliente.TransferenciaRecebida(EventoId.Novo(criadaEm), usuario, Guid.CreateVersion7(), 10m, "Ana", criadaEm)));
        await contexto.SaveChangesAsync(Ct);
        return usuario;
    }

    private async Task<int> ContarAsync(UsuarioId usuario)
    {
        await using var contexto = factory.CriarContextoNotificacoes();
        return await contexto.NotificacoesCliente.CountAsync(n => n.UsuarioId == usuario, Ct);
    }

    [Fact]
    public async Task Com91Dias_Apagada_Com89_Mantida()
    {
        var antiga = await CriarAsync(1, TimeSpan.FromDays(91));
        var recente = await CriarAsync(1, TimeSpan.FromDays(89));

        await using (var contexto = factory.CriarContextoNotificacoes())
        {
            Assert.True(await Limpeza(contexto).ExecutarAsync(Ct) >= 1);
        }

        Assert.Equal((0, 1), (await ContarAsync(antiga), await ContarAsync(recente)));
    }

    [Fact]
    public async Task MaisQueUmLote_ApagaTudoNaMesmaRodada()
    {
        var usuario = await CriarAsync(LimpezaNotificacoes.TamanhoLote * 2 + 500, TimeSpan.FromDays(120));

        await using (var contexto = factory.CriarContextoNotificacoes())
        {
            Assert.True(await Limpeza(contexto).ExecutarAsync(Ct) >= LimpezaNotificacoes.TamanhoLote * 2 + 500);
        }

        Assert.Equal(0, await ContarAsync(usuario));
    }

    [Fact]
    public async Task DuasInstanciasAoMesmoTempo_SemErro()
    {
        var usuario = await CriarAsync(LimpezaNotificacoes.TamanhoLote + 200, TimeSpan.FromDays(100));
        await using var primeiro = factory.CriarContextoNotificacoes();
        await using var segundo = factory.CriarContextoNotificacoes();

        var apagadas = await Task.WhenAll(Limpeza(primeiro).ExecutarAsync(Ct), Limpeza(segundo).ExecutarAsync(Ct));

        Assert.True(apagadas.Sum() >= LimpezaNotificacoes.TamanhoLote + 200);
        Assert.Equal(0, await ContarAsync(usuario));
    }
}
