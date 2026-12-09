using System.Net;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Avisos à bandeira pelo Worker (specs/025-bandeira-externa, R7; T058, T086): API + Worker + RabbitMQ + bandeira
/// simulada, com intervalos de nova tentativa curtos (fábrica do Worker). O pagamento de fatura até a bandeira é coberto
/// pelo e2e com o ambiente completo (faturas.spec.ts).
/// </summary>
[Collection(nameof(AvisosBandeiraEmSequencia))]
public class AvisosBandeiraTests(AmbienteMensageria ambiente) : IClassFixture<AmbienteMensageria>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        ambiente.Api.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    private async Task<(HttpClient Client, CartaoTeste Cartao)> CompraAprovadaAsync(decimal valor)
    {
        await ambiente.Worker.IniciarProntoAsync();
        var client = ambiente.Api.CreateClient();
        var pf = await CriarPfAsync(client);
        var cartao = await EmitirCartaoAsync(client, pf);
        var lojista = await CriarPjAsync(client);
        var cobranca = await EmitirAsync(client, lojista, valor);
        using var resposta = await PagarAsync(client, cartao, cobranca);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (client, cartao);
    }

    [Fact]
    public async Task CompraAprovada_ConfirmadaNaBandeiraPeloWorker_EAFilaDeEsperaPorIntervalo()
    {
        var (client, cartao) = await CompraAprovadaAsync(300m);
        using var _ = client;
        var naBandeira = ambiente.Api.Bandeira.CartaoPorNumero(cartao.Numero)!;

        Assert.True(await BankWorkerFactory.AguardarAsync(() => Task.FromResult(
            ambiente.Api.Bandeira.Autorizacoes().Any(a => a.CartaoId == naBandeira.Id && a.Confirmada))));
        Assert.Equal(300m, naBandeira.Utilizado);
    }

    [Fact]
    public async Task BandeiraForaDoArNaConfirmacao_OAvisoChegaQuandoElaVolta()
    {
        ambiente.Api.Bandeira.Normalizar();
        await ambiente.Worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();
        var pf = await CriarPfAsync(client);
        var cartao = await EmitirCartaoAsync(client, pf);
        var lojista = await CriarPjAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 50m);
        using (var resposta = await PagarAsync(client, cartao, cobranca))
        {
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        }

        // O Worker pode ter confirmado já; a regra é: confirmações chegam mesmo depois de uma falha.
        var naBandeira = ambiente.Api.Bandeira.CartaoPorNumero(cartao.Numero)!;
        ambiente.Api.Bandeira.StatusForcado = HttpStatusCode.ServiceUnavailable;
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        ambiente.Api.Bandeira.Normalizar();

        Assert.True(await BankWorkerFactory.AguardarAsync(() => Task.FromResult(
            ambiente.Api.Bandeira.Autorizacoes().Any(a => a.CartaoId == naBandeira.Id && a.Confirmada))));
    }
}

/// <summary>
/// As classes de avisos com o Worker rodam uma depois da outra: em paralelo, a carga estica a janela de falha forçada de
/// <see cref="AvisosBandeiraTests"/> e abre o circuito da bandeira (specs/026-parcelamento-compras, T061).
/// </summary>
[CollectionDefinition(nameof(AvisosBandeiraEmSequencia))]
public sealed class AvisosBandeiraEmSequencia;
