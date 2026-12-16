using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.SharedKernel.Infrastructure.Hospedagem;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Expiração registrada pelo Worker e aviso ao lojista (specs/030-cobrancas-recebidas, US5; FR-004, FR-005, FR-025; R8;
/// T051). API e Worker no mesmo relógio, cada teste no seu mês de 2030, com o cartão ainda válido. Com o intervalo padrão, de 60 s e nunca
/// além da meia-noite de Brasília (<c>RotinaDiariaHospedadaTests</c>), a rodada e a entrega cabem nos 15 minutos de SC-002.
/// </summary>
public class ExpiracaoCobrancasTests(AmbienteNotificacoesFatura ambiente) : IClassFixture<AmbienteNotificacoesFatura>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BankWorkerFactory Worker => ambiente.Worker;

    public void Dispose()
    {
        ambiente.Api.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    private static async Task<ResumoExpiracao> RodadaAsync(BankWorkerFactory worker)
    {
        await using var escopo = worker.Services.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<ExpirarCobrancas>().ExecutarAsync(Ct);
    }

    private async Task<Dictionary<Guid, StatusCobranca>> GravadasAsync(params Guid[] ids)
    {
        var procuradas = ids.Select(CobrancaId.De).ToList();
        await using var contexto = ambiente.Api.CriarContextoCobrancas();
        return await contexto.Cobrancas.AsNoTracking().Where(c => procuradas.Contains(c.Id)).ToDictionaryAsync(c => c.Id.Valor, c => c.Status, Ct);
    }

    private async Task<int> EventosAsync(Guid cobranca)
    {
        await using var contexto = ambiente.Api.CriarContexto();
        return contexto.EventosOutbox.AsNoTracking().AsEnumerable()
            .Count(e => e.Tipo == "cobranca.expirada" && e.Payload.Contains(cobranca.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task RodadasSimultaneas_UmEventoEUmaNotificacao_SoParaOLojista()
    {
        using var client = ambiente.Api.CreateClient();
        var lojista = await CriarLojistaAsync(ambiente.Api, client);
        var pf = await CriarPfComCartaoAsync(ambiente.Api, client);
        ambiente.Api.Relogio.Agora = Brasilia(2030, 3, 13);
        var cobranca = await RecusaCobrancaTests.EmitirParaAsync(client, lojista, pf.Conta, prazoDias: 3);
        var antes = Worker.Somar("bank.cobrancas.expiradas");

        ambiente.Api.Relogio.Agora = Brasilia(2030, 3, 16, 23, 59, 59); // sábado, último dia
        await RodadaAsync(Worker);
        Assert.Equal(StatusCobranca.Pendente, (await GravadasAsync(cobranca))[cobranca]);

        ambiente.Api.Relogio.Agora = Brasilia(2030, 3, 17, 0); // domingo
        var rodadas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RodadaAsync(Worker)));

        Assert.Equal((1, 0), (rodadas.Sum(r => r.Expiradas), rodadas.Sum(r => r.Falhas)));
        Assert.Equal(StatusCobranca.Expirada, (await GravadasAsync(cobranca))[cobranca]);
        Assert.Equal(1, await EventosAsync(cobranca));
        Assert.Equal(1, Worker.Somar("bank.cobrancas.expiradas") - antes);

        var aviso = await AvisoDeRecusaTests.AguardarUnicaAsync(client, lojista);
        Assert.Equal("CobrancaExpirada", aviso.GetProperty("tipo").GetString());
        Assert.StartsWith("A sua cobrança de R$ 250,00 para ", aviso.GetProperty("mensagem").GetString(), StringComparison.Ordinal);
        Assert.EndsWith(" expirou sem resposta.", aviso.GetProperty("mensagem").GetString(), StringComparison.Ordinal);
        Assert.Equal(cobranca, aviso.GetProperty("recurso").GetProperty("id").GetGuid());
        var daPf = (await GetOkAsync(client, pf.Conta.Token, ApiNotificacoes.Notificacoes)).GetProperty("itens").EnumerateArray();
        Assert.DoesNotContain(daPf, i => i.GetProperty("tipo").GetString() == "CobrancaExpirada");
    }

    [Fact]
    public async Task PagaRecusadaCanceladaEPorLink_NaoMudam()
    {
        using var client = ambiente.Api.CreateClient();
        var lojista = await CriarLojistaAsync(ambiente.Api, client);
        var pf = await CriarPfComCartaoAsync(ambiente.Api, client);
        ambiente.Api.Relogio.Agora = Brasilia(2030, 4, 5);
        var paga = await RecusaCobrancaTests.EmitirParaAsync(client, lojista, pf.Conta, prazoDias: 1);
        var recusada = await RecusaCobrancaTests.EmitirParaAsync(client, lojista, pf.Conta, prazoDias: 1);
        var cancelada = await RecusaCobrancaTests.EmitirParaAsync(client, lojista, pf.Conta, prazoDias: 1);
        var porLink = await EmitirAsync(client, lojista);
        await PostOkAsync(client, pf.Conta.Token, $"{Cobrancas}/{paga}/aprovar", chave: Guid.NewGuid());
        await PostOkAsync(client, pf.Conta.Token, $"{Cobrancas}/{recusada}/recusar");
        await PostOkAsync(client, lojista.Token, $"{Cobrancas}/{cancelada}/cancelar");

        ambiente.Api.Relogio.Agora = Brasilia(2030, 4, 20);
        await RodadaAsync(Worker);

        Assert.Equal(
            new Dictionary<Guid, StatusCobranca>
            {
                [paga] = StatusCobranca.Paga,
                [recusada] = StatusCobranca.Recusada,
                [cancelada] = StatusCobranca.Cancelada,
                [porLink] = StatusCobranca.Pendente,
            },
            await GravadasAsync(paga, recusada, cancelada, porLink));
        foreach (var id in new[] { paga, recusada, cancelada, porLink })
        {
            Assert.Equal(0, await EventosAsync(id));
        }
    }

    /// <summary>Vencida com a rotina parada: o próximo Worker que sobe registra a expiração na partida (FR-005).</summary>
    [Fact]
    public async Task VencidaComARotinaParada_ExpiraNaPartidaSeguinte()
    {
        using var client = ambiente.Api.CreateClient();
        var lojista = await CriarLojistaAsync(ambiente.Api, client);
        var pf = await CriarPfComCartaoAsync(ambiente.Api, client);
        ambiente.Api.Relogio.Agora = Brasilia(2030, 5, 3);
        var cobranca = await RecusaCobrancaTests.EmitirParaAsync(client, lojista, pf.Conta, prazoDias: 1);
        ambiente.Api.Relogio.Agora = Brasilia(2030, 5, 10);

        await using var outro = new BankWorkerFactory(ambiente.Api.ConnectionString, Worker.Broker, servicos =>
        {
            servicos.AddSingleton<TimeProvider>(ambiente.Api.Relogio);
            servicos.PostConfigure<RotinaDiariaOptions>(o => o.Habilitado = true);
        }, ambiente.Api.Bandeira, ambiente.Api.ChaveCartoes);
        outro.Iniciar();

        Assert.True(await BankWorkerFactory.AguardarAsync(async () => (await GravadasAsync(cobranca))[cobranca] == StatusCobranca.Expirada), "A cobrança não expirou na partida.");
        Assert.Equal(1, await EventosAsync(cobranca));
        await AvisoDeRecusaTests.AguardarUnicaAsync(client, lojista);
    }
}
