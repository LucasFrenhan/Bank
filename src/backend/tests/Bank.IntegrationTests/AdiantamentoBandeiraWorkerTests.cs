using System.Net;
using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Adiantamento de fatura avisado à bandeira pelo Worker (specs/026-parcelamento-compras, T061). Ambiente próprio: o
/// circuito da bandeira não é compartilhado com os testes que forçam falhas em <see cref="AvisosBandeiraTests"/>.
/// </summary>
[Collection(nameof(AvisosBandeiraEmSequencia))]
public class AdiantamentoBandeiraWorkerTests(AmbienteMensageria ambiente) : IClassFixture<AmbienteMensageria>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        ambiente.Api.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Adiantamento até a bandeira pelo Worker (specs/026-parcelamento-compras, US4 cenário 7; FR-017; SC-005; T061): a
    /// parcela 3 de uma compra em 3x, adiantada, libera exatamente o valor dela, e a cópia do limite sobe o mesmo valor.
    /// A soma das liberações com fatura de sequência 2 está em <see cref="AdiantamentoFaturaTests"/>.
    /// </summary>
    [Fact]
    public async Task AdiantamentoDaParcela3_LiberaOValorDelaNaBandeira()
    {
        await ambiente.Worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();
        var pf = await CriarPfAsync(client);
        var cartao = await EmitirCartaoAsync(client, pf);
        var lojista = await CriarPjAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 300.00m);
        using (var resposta = await PagarAsync(client, cartao, cobranca, corpo: new
        {
            nomeTitularCartao = "LUCAS SILVA", numeroCartao = cartao.Numero, validade = cartao.Validade, cvv = cartao.Cvv, parcelas = 3,
        }))
        {
            Assert.True(resposta.StatusCode == HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        }

        var naBandeira = ambiente.Api.Bandeira.CartaoPorNumero(cartao.Numero)!;
        Assert.True(await BankWorkerFactory.AguardarAsync(() => Task.FromResult(
            ambiente.Api.Bandeira.Autorizacoes().Any(a => a.CartaoId == naBandeira.Id && a.Confirmada))));
        var limite = await LimiteDisponivelAsync(client, cartao);
        var ultima = (await GetOkAsync(client, pf.Token, Faturas)).GetProperty("itens").EnumerateArray()
            .Select(f => f.GetProperty("competencia").GetString()!).Max(StringComparer.Ordinal)!;

        await CreditarAsync(pf, 100.00m); // nesta fábrica a carteira começa sem saldo
        using (var adiantamento = await PagarFaturaAsync(client, cartao, ultima))
        {
            Assert.Equal(HttpStatusCode.OK, adiantamento.StatusCode);
        }

        Assert.True(await BankWorkerFactory.AguardarAsync(() => Task.FromResult(naBandeira.Utilizado == 200.00m)));
        Assert.True(await BankWorkerFactory.AguardarAsync(async () => await LimiteDisponivelAsync(client, cartao) == limite + 100.00m));
    }

    private async Task CreditarAsync(ContaTeste conta, decimal valor)
    {
        await using var escopo = ambiente.Api.CriarEscopo();
        var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>();
        await unidade.IniciarAsync(Ct);
        await escopo.ServiceProvider.GetRequiredService<IMovimentacaoContas>().CreditarAsync(
            new Movimentacao(CarteiraId.De(conta.CarteiraId), valor, TipoLancamento.Transferencia, OrigemId.De(Guid.CreateVersion7()), "Teste", DateTimeOffset.UtcNow), Ct);
        Assert.True((await unidade.ConfirmarAsync(Ct)).Sucesso);
    }
}
