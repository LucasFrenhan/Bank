using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Diagnóstico da integração com a bandeira (specs/025-bandeira-externa, US5, R12; T090 a T092): trace propagado até a
/// bandeira (no <see cref="TlsBandeiraTests"/>, com o handler HTTP real), métricas de duração e recusas, e nenhum dado
/// sensível em logs ou spans.
/// </summary>
public class TelemetriaBandeiraTests(TelemetriaCompletaApiFactory factory) : IClassFixture<TelemetriaCompletaApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    private async Task<(HttpClient Client, CartaoTeste Cartao, ContaTeste Lojista)> PrepararAsync()
    {
        var client = factory.CreateClient();
        var cartao = await EmitirCartaoAsync(client, await CriarPfAsync(client));
        return (client, cartao, await CriarPjAsync(client));
    }

    [Fact]
    public async Task Metricas_DuracaoPorOperacao_RecusaIndisponivel_ECircuito()
    {
        factory.IniciarCapturaDeMetricas();
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await ComprarAsync(client, cartao, lojista, 1m);
        factory.Bandeira.StatusForcado = HttpStatusCode.InternalServerError;
        using (var indisponivel = await PagarAsync(client, cartao, await EmitirAsync(client, lojista, 1m)))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, indisponivel.StatusCode);
        }

        var medicoes = factory.Medicoes.ToList();
        Assert.Contains(medicoes, m => m.Nome == "bank.cartoes.bandeira.duracao" && m.Tags["operacao"] == "registrar" && m.Tags["resultado"] == "sucesso");
        Assert.Contains(medicoes, m => m.Nome == "bank.cartoes.bandeira.duracao" && m.Tags["operacao"] == "autorizar" && m.Tags["resultado"] == "indisponivel");
        Assert.Contains(medicoes, m => m.Nome == "bank.cobrancas.autorizacoes" && m.Tags["resultado"] == "servico-pagamento-indisponivel");
    }

    [Fact]
    public async Task NumeroCvvEChaveDeApi_ForaDeLogsESpans()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await ComprarAsync(client, cartao, lojista, 1m);
        factory.Bandeira.MotivoForcado = "limite-insuficiente";
        using (await PagarAsync(client, cartao, await EmitirAsync(client, lojista, 1m)))
        {
        }

        factory.Bandeira.Normalizar();
        factory.Bandeira.ForaDoAr = true;
        using (await PagarAsync(client, cartao, await EmitirAsync(client, lojista, 1m)))
        {
        }

        var textos = factory.Logs.ToList()
            .SelectMany(l => (l.Attributes ?? []).Select(a => $"{a.Key}={a.Value}").Append(l.FormattedMessage ?? string.Empty))
            .Concat(factory.Spans.ToList().SelectMany(s => s.TagObjects.Select(t => $"{t.Key}={t.Value}").Append(s.DisplayName)))
            .ToList();
        Assert.NotEmpty(textos);
        Assert.DoesNotContain(textos, t => t.Contains(cartao.Numero, StringComparison.Ordinal));
        Assert.DoesNotContain(textos, t => t.Contains("cvv=" + cartao.Cvv, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(textos, t => t.Contains(BankApiFactory.ChaveApiBandeira, StringComparison.Ordinal));
    }
}
