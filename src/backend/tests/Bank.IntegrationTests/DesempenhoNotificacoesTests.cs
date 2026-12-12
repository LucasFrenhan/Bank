using System.Diagnostics;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Notificacoes.Infrastructure.Persistencia;
using Bank.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiNotificacoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Meta de desempenho do sino (specs/028-notificacoes-clientes, SC-004; research R10; T019): com 10.000 notificações de um
/// usuário, metade não lidas, a contagem e a primeira página respondem em menos de 1 s pela API, com alvo interno de
/// 200 ms no banco. Mede a melhor de algumas rodadas, depois do aquecimento.
/// </summary>
[Collection(nameof(DesempenhoIsolado))]
public class DesempenhoNotificacoesTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private const int Quantidade = 10_000;
    private const int Rodadas = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DezMilNotificacoes_ContagemEPrimeiraPaginaRapidas()
    {
        using var client = factory.CreateClient();
        var ana = await CriarPfAsync(client);
        var outro = await CriarPfAsync(client);
        await GravarEmMassaAsync(ana.UsuarioId, Quantidade);
        await GravarEmMassaAsync(outro.UsuarioId, Quantidade / 2);

        var api = await MelhorAsync(async () =>
        {
            Assert.Equal(Quantidade / 2, (await GetOkAsync(client, ana.Token, Contagem)).GetProperty("naoLidas").GetInt32());
            Assert.Equal(Quantidade, (await GetOkAsync(client, ana.Token, Notificacoes)).GetProperty("totalItens").GetInt32());
        });

        await using var escopo = factory.CriarEscopo();
        var caixa = escopo.ServiceProvider.GetRequiredService<ICaixaNotificacoes>();
        var usuario = UsuarioId.De(ana.UsuarioId);
        var corte = DateTimeOffset.UtcNow.AddDays(-90);
        var banco = await MelhorAsync(async () =>
        {
            await caixa.ContarNaoLidasAsync(usuario, corte, Ct);
            await caixa.ListarAsync(usuario, somenteNaoLidas: false, corte, 0, 20, Ct);
        });

        Assert.True(api < TimeSpan.FromSeconds(1), $"API: {api.TotalMilliseconds:F0} ms");
        Assert.True(banco < TimeSpan.FromMilliseconds(200), $"Banco: {banco.TotalMilliseconds:F0} ms");
    }

    private static async Task<TimeSpan> MelhorAsync(Func<Task> acao)
    {
        await acao(); // aquecimento
        var melhor = TimeSpan.MaxValue;
        for (var i = 0; i < Rodadas; i++)
        {
            var relogio = Stopwatch.StartNew();
            await acao();
            melhor = relogio.Elapsed < melhor ? relogio.Elapsed : melhor;
        }

        return melhor;
    }

    private async Task GravarEmMassaAsync(Guid usuarioId, int quantidade)
    {
        var agora = DateTimeOffset.UtcNow;
        foreach (var lote in Enumerable.Range(0, quantidade).Chunk(2_000))
        {
            await using var escopo = factory.CriarEscopo();
            var contexto = escopo.ServiceProvider.GetRequiredService<NotificacoesDbContext>();
            contexto.ChangeTracker.AutoDetectChangesEnabled = false;
            foreach (var i in lote)
            {
                var n = NotificacaoCliente.PagamentoCobrancaAprovado(
                    EventoId.De(Guid.CreateVersion7()), UsuarioId.De(usuarioId), Guid.CreateVersion7(), 10m, agora.AddMinutes(-i));
                if (i % 2 == 0)
                {
                    n.MarcarLida(agora);
                }

                contexto.NotificacoesCliente.Add(n);
            }

            await contexto.SaveChangesAsync(Ct);
        }

        await using (var escopo = factory.CriarEscopo())
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<NotificacoesDbContext>();
            await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlRawAsync(
                contexto.Database, "ANALYZE notificacoes.notificacoes_cliente", Ct);
        }
    }
}
