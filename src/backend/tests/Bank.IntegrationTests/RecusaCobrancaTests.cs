using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>Recusa da cobrança direcionada (specs/030-cobrancas-recebidas, US3; FR-018 a FR-020; R5, R7; T034).</summary>
public class RecusaCobrancaTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    internal static async Task<Guid> EmitirParaAsync(HttpClient client, ContaTeste lojista, ContaTeste destinataria, int prazoDias = 7, decimal valor = 250m) =>
        (await PostOkAsync(client, lojista.Token, Cobrancas,
            new { valor, descricao = "Pedido sigiloso", destinatarioDocumento = destinataria.Documento, prazoDias }, status: HttpStatusCode.Created)).GetProperty("cobrancaId").GetGuid();

    private async Task<int> EventosAsync(Guid cobranca)
    {
        await using var contexto = factory.CriarContexto();
        return contexto.EventosOutbox.AsNoTracking().AsEnumerable().Count(e => e.Tipo == "cobranca.recusada" && e.Payload.Contains(cobranca.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pendente_Recusada_ComDataEEventoSemDescricao()
    {
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var pf = await CriarPfComCartaoAsync(factory, client);
        var cobranca = await EmitirParaAsync(client, lojista, pf.Conta);

        var json = await PostOkAsync(client, pf.Conta.Token, $"{Cobrancas}/{cobranca}/recusar");

        Assert.Equal("Recusada", json.GetProperty("status").GetString());
        var recusadaEm = json.GetProperty("recusadaEm").GetDateTimeOffset();
        var daLoja = await GetOkAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}");
        Assert.Equal(("Recusada", recusadaEm), (daLoja.GetProperty("status").GetString(), daLoja.GetProperty("recusadaEm").GetDateTimeOffset()));

        await using var contexto = factory.CriarContexto();
        var evento = contexto.EventosOutbox.AsNoTracking().AsEnumerable().Single(e => e.Tipo == "cobranca.recusada" && e.Payload.Contains(cobranca.ToString(), StringComparison.Ordinal));
        Assert.Equal(recusadaEm, evento.OcorridoEm);
        using var payload = JsonDocument.Parse(evento.Payload);
        Assert.Equal(
            (lojista.UsuarioId, pf.Conta.UsuarioId, 250m),
            (payload.RootElement.GetProperty("lojistaUsuarioId").GetGuid(), payload.RootElement.GetProperty("destinatarioUsuarioId").GetGuid(), payload.RootElement.GetProperty("valor").GetDecimal()));
        Assert.DoesNotContain("sigiloso", evento.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain(pf.Conta.Documento, evento.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IdInvalido400_SemToken401_Pj403()
    {
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var outraPj = await CriarLojistaAsync(factory, client);
        var pf = await CriarPfComCartaoAsync(factory, client);
        var caminho = $"{Cobrancas}/{await EmitirParaAsync(client, lojista, pf.Conta)}/recusar";

        using var invalida = await PostAsync(client, pf.Conta.Token, $"{Cobrancas}/x/recusar");
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        using var corpo = JsonDocument.Parse(await invalida.Content.ReadAsStringAsync(Ct));
        Assert.True(corpo.RootElement.GetProperty("errors").TryGetProperty("cobrancaId", out _));

        using var semToken = await client.PostAsync(new Uri(caminho, UriKind.Relative), null, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, semToken.StatusCode);

        foreach (var pj in new[] { lojista, outraPj })
        {
            using var proibida = await PostAsync(client, pj.Token, caminho);
            Assert.Equal(HttpStatusCode.Forbidden, proibida.StatusCode);
        }
    }

    [Fact]
    public async Task OutraPf_PorLink_OuInexistente_404Igual()
    {
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var pf = await CriarPfComCartaoAsync(factory, client);
        var outra = await CriarPfComCartaoAsync(factory, client);
        var direcionada = await EmitirParaAsync(client, lojista, pf.Conta);
        var porLink = await EmitirAsync(client, lojista);

        foreach (var id in new[] { direcionada, porLink, Guid.NewGuid() })
        {
            using var resposta = await PostAsync(client, outra.Conta.Token, $"{Cobrancas}/{id}/recusar");
            await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.NotFound, Tipo("cobranca-nao-encontrada"));
        }

        Assert.Equal((0, 0), (await EventosAsync(direcionada), await EventosAsync(porLink)));
    }

    [Fact]
    public async Task PagaCanceladaRecusadaOuVencida_409_SemEventoNovo()
    {
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var pf = await CriarPfComCartaoAsync(factory, client);
        factory.Relogio.Agora = Brasilia(2031, 3, 10);
        var paga = await EmitirParaAsync(client, lojista, pf.Conta);
        var cancelada = await EmitirParaAsync(client, lojista, pf.Conta);
        var recusada = await EmitirParaAsync(client, lojista, pf.Conta);
        var vencida = await EmitirParaAsync(client, lojista, pf.Conta, prazoDias: 1);
        await PostOkAsync(client, pf.Conta.Token, $"{Cobrancas}/{paga}/aprovar", chave: Guid.NewGuid());
        await PostOkAsync(client, lojista.Token, $"{Cobrancas}/{cancelada}/cancelar");
        await PostOkAsync(client, pf.Conta.Token, $"{Cobrancas}/{recusada}/recusar");
        factory.Relogio.Agora = Brasilia(2031, 3, 12, 0);

        foreach (var (id, eventos) in new[] { (paga, 0), (cancelada, 0), (recusada, 1), (vencida, 0) })
        {
            using var resposta = await PostAsync(client, pf.Conta.Token, $"{Cobrancas}/{id}/recusar");
            await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.Conflict, Tipo("cobranca-nao-pendente"));
            Assert.Equal(eventos, await EventosAsync(id));
        }

        using var aprovacao = await PostAsync(client, pf.Conta.Token, $"{Cobrancas}/{recusada}/aprovar", chave: Guid.NewGuid());
        await ApiBank.AssertProblemaAsync(aprovacao, HttpStatusCode.Conflict, Tipo("cobranca-nao-pendente"));
    }
}

/// <summary>Da recusa até a caixa do lojista, com o Worker (specs/030-cobrancas-recebidas, US3; FR-021, SC-002; T034).</summary>
public class AvisoDeRecusaTests(AmbienteMensageria ambiente) : IClassFixture<AmbienteMensageria>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Recusada_UmaNotificacaoAoLojista_NenhumaAPf_MesmoReentregue()
    {
        await ambiente.Worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartao = await EmitirCartaoAsync(client, await CriarPfAsync(client));
        var cobranca = await RecusaCobrancaTests.EmitirParaAsync(client, pj, cartao.Conta);

        await PostOkAsync(client, cartao.Conta.Token, $"{Cobrancas}/{cobranca}/recusar");

        var notificacao = await AguardarUnicaAsync(client, pj);
        Assert.Equal("CobrancaRecusada", notificacao.GetProperty("tipo").GetString());
        Assert.EndsWith(" recusou a sua cobrança de R$ 250,00.", notificacao.GetProperty("mensagem").GetString(), StringComparison.Ordinal);
        Assert.Equal(("cobranca", cobranca), (notificacao.GetProperty("recurso").GetProperty("tipo").GetString(), notificacao.GetProperty("recurso").GetProperty("id").GetGuid()));

        await ReentregarAsync(ambiente, "cobranca.recusada", cobranca);

        Assert.Equal(1, (await GetOkAsync(client, pj.Token, ApiNotificacoes.Notificacoes)).GetProperty("totalItens").GetInt32());
        var daPf = (await GetOkAsync(client, cartao.Conta.Token, ApiNotificacoes.Notificacoes)).GetProperty("itens").EnumerateArray();
        Assert.DoesNotContain(daPf, i => i.GetProperty("tipo").GetString() == "CobrancaRecusada");
    }

    /// <summary>A única notificação da conta, em menos de um minuto (SC-002).</summary>
    internal static async Task<JsonElement> AguardarUnicaAsync(HttpClient client, ContaTeste conta, string? tipo = null)
    {
        JsonElement[] itens = [];
        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
        {
            itens = [.. (await GetOkAsync(client, conta.Token, ApiNotificacoes.Notificacoes)).GetProperty("itens").EnumerateArray()
                .Where(i => tipo is null || i.GetProperty("tipo").GetString() == tipo)];
            return itens.Length > 0;
        }, TimeSpan.FromMinutes(1)), "A notificação não apareceu.");
        return Assert.Single(itens);
    }

    /// <summary>Entrega de novo a mensagem do outbox e espera o consumidor descartá-la como duplicada.</summary>
    internal static async Task ReentregarAsync(AmbienteMensageria ambiente, string tipo, Guid cobranca)
    {
        await using var contexto = ambiente.Api.CriarContexto();
        var evento = contexto.EventosOutbox.AsNoTracking().AsEnumerable().Single(e => e.Tipo == tipo && e.Payload.Contains(cobranca.ToString(), StringComparison.Ordinal));
        var (conexao, canal) = await ambiente.Worker.AbrirCanalAsync(Ct);
        await using (conexao)
        await using (canal)
        {
            await BankWorkerFactory.PublicarAsync(canal, evento.Payload, evento.Id.Valor.ToString(), tipo: tipo, routingKey: tipo, cancellationToken: Ct);
        }

        Assert.True(await BankWorkerFactory.AguardarAsync(() => ambiente.Worker.Medicoes.Any(m =>
            m.Nome == "banco.eventos.processados" && m.Tags["tipo_evento"] == tipo && m.Tags["status"] == "duplicado")));
    }
}
