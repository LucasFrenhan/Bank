using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiNotificacoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Gatilhos das notificações ao cliente, consumidos pelo Worker (specs/028-notificacoes-clientes, US2 e US5; FR-005–FR-015;
/// SC-001, SC-003): a notificação aparece na caixa do destinatário pela API, uma vez só, mesmo com reentrega.
/// </summary>
public class NotificacoesClienteGatilhosTests(AmbienteMensageria ambiente) : IClassFixture<AmbienteMensageria>
{
    private static readonly TimeSpan UmMinuto = TimeSpan.FromMinutes(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TransferenciaConcluida_RecebedorNotificadoUmaVez_PagadorNao()
    {
        await ambiente.Worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();
        var ana = await CriarPfAsync(client);
        var bruno = await CriarPfAsync(client);
        var relogio = Stopwatch.StartNew();

        using (var resposta = await TransferirAsync(client, ana, bruno.Documento, 1.50m))
        {
            Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        }

        JsonElement itens = default;
        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
        {
            itens = (await GetOkAsync(client, bruno.Token, Notificacoes)).GetProperty("itens");
            return itens.GetArrayLength() == 1;
        }, UmMinuto), "A notificação do recebedor não apareceu em até 1 minuto (SC-003).");
        Assert.True(relogio.Elapsed < UmMinuto);

        var notificacao = itens[0];
        Assert.Equal(("TransferenciaRecebida", "Transferência recebida"), (notificacao.GetProperty("tipo").GetString(), notificacao.GetProperty("titulo").GetString()));
        Assert.StartsWith("Você recebeu R$ 1,50 de ", notificacao.GetProperty("mensagem").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain(ana.Documento, notificacao.GetProperty("mensagem").GetString(), StringComparison.Ordinal);
        Assert.Equal("transferencia", notificacao.GetProperty("recurso").GetProperty("tipo").GetString());
        Assert.Equal(0, (await GetOkAsync(client, ana.Token, Contagem)).GetProperty("naoLidas").GetInt32());

        // Auditoria igual à de antes (FR-014).
        var evento = await EventoDoOutboxAsync("transferencia.concluida", notificacao.GetProperty("recurso").GetProperty("id").GetGuid());
        await using (var contexto = ambiente.Api.CriarContextoNotificacoes())
        {
            Assert.Equal(2, await contexto.NotificacoesAuditoria.CountAsync(n => n.EventoId == EventoId.De(evento.Id), Ct));
        }

        // Reentrega do mesmo evento (SC-001).
        await RepublicarAsync(evento, "transferencia.concluida");
        Assert.True(await BankWorkerFactory.AguardarAsync(() => ambiente.Worker.Medicoes.Any(m =>
            m.Nome == "banco.eventos.processados" && m.Tags["status"] == "duplicado")));
        Assert.Equal(1, (await GetOkAsync(client, bruno.Token, Notificacoes)).GetProperty("totalItens").GetInt32());
        await using (var contexto = ambiente.Api.CriarContextoNotificacoes())
        {
            Assert.Equal(1, await contexto.NotificacoesCliente.CountAsync(n => n.EventoId == EventoId.De(evento.Id), Ct));
        }
    }

    internal async Task<(Guid Id, string Payload)> EventoDoOutboxAsync(string tipo, Guid recursoId)
    {
        await using var contexto = ambiente.Api.CriarContexto();
        var evento = contexto.EventosOutbox.AsNoTracking().AsEnumerable()
            .Single(e => e.Tipo == tipo && e.Payload.Contains(recursoId.ToString(), StringComparison.Ordinal));
        return (evento.Id.Valor, evento.Payload);
    }

    internal async Task RepublicarAsync((Guid Id, string Payload) evento, string tipo)
    {
        var (conexao, canal) = await ambiente.Worker.AbrirCanalAsync(Ct);
        await using (conexao)
        await using (canal)
        {
            await BankWorkerFactory.PublicarAsync(canal, evento.Payload, evento.Id.ToString(), tipo: tipo, routingKey: tipo, cancellationToken: Ct);
        }
    }
}
