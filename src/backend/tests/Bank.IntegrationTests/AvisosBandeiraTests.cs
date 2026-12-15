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

    /// <summary>
    /// A bandeira recusa as 5 primeiras confirmações: o bastante para esgotar a nova tentativa HTTP de duas entregas, passar
    /// pelas filas de espera e atingir o mínimo de chamadas do circuito. O aviso chega na entrega seguinte à volta dela.
    /// </summary>
    [Fact]
    public async Task BandeiraForaDoArNaConfirmacao_OAvisoChegaQuandoElaVolta()
    {
        var bandeira = ambiente.Api.Bandeira;
        bandeira.Normalizar();
        bandeira.FalhasNaConfirmacao = 5; // antes da compra: o Worker não tem como confirmar primeiro
        var (client, cartao) = await CompraAprovadaAsync(50m);
        using var _ = client;
        var naBandeira = bandeira.CartaoPorNumero(cartao.Numero)!;

        Assert.True(await BankWorkerFactory.AguardarAsync(
            () => bandeira.Autorizacoes().Any(a => a.CartaoId == naBandeira.Id && a.Confirmada), TimeSpan.FromSeconds(30)));
        Assert.Equal(0, bandeira.FalhasNaConfirmacao);
    }
}

/// <summary>
/// As classes de avisos com o Worker rodam uma depois da outra, para não somar a carga de vários Workers
/// (specs/026-parcelamento-compras, T061).
/// </summary>
[CollectionDefinition(nameof(AvisosBandeiraEmSequencia))]
public sealed class AvisosBandeiraEmSequencia;
