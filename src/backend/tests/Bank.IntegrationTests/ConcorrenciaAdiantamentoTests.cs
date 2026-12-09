using System.Net;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;

namespace Bank.IntegrationTests;

/// <summary>
/// Compras parceladas e adiantamento simultâneos no mesmo cartão (specs/026-parcelamento-compras, FR-020; research R6;
/// SC-006; T060): o bloqueio do cartão serializa os dois, então nenhuma parcela entra em fatura já paga, há no máximo uma
/// fatura não paga por competência e a soma das faturas é a soma das compras.
/// </summary>
public class ConcorrenciaAdiantamentoTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private const int Compras = 6;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task ComprasParceladasEAdiantamentoSimultaneos_NenhumaParcelaEmFaturaPaga()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 5000m);
        var lojista = await CriarLojistaAsync(factory, client);
        factory.Relogio.Agora = Brasilia(2027, 5, 15, 10);
        await ComprarAsync(client, cartao, lojista, 100.00m);
        var cobrancas = new List<Guid>();
        for (var i = 0; i < Compras; i++)
        {
            cobrancas.Add(await EmitirAsync(client, lojista, 90.00m));
        }

        var pagamentos = cobrancas.Select(c => PagarAsync(client, cartao, c, corpo: new
        {
            nomeTitularCartao = "LUCAS SILVA", numeroCartao = cartao.Numero, validade = cartao.Validade, cvv = cartao.Cvv, parcelas = 3,
        })).ToList();
        var adiantamento = PagarFaturaAsync(client, cartao, "2027-06");
        var respostas = await Task.WhenAll([.. pagamentos, adiantamento]);

        try
        {
            Assert.All(respostas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        }
        finally
        {
            foreach (var resposta in respostas)
            {
                resposta.Dispose();
            }
        }

        await using var cartoes = factory.CriarContextoCartoes();
        var usuario = Bank.Modulos.Identidade.Contratos.UsuarioId.De(cartao.Conta.UsuarioId);
        var cartaoId = (await cartoes.Cartoes.AsNoTracking().SingleAsync(c => c.UsuarioId == usuario, Ct)).Id;
        var faturas = await cartoes.Faturas.AsNoTracking().Where(f => f.CartaoId == cartaoId).ToListAsync(Ct);
        var lancamentos = await cartoes.LancamentosFatura.AsNoTracking()
            .Where(l => faturas.Select(f => f.Id).Contains(l.FaturaId)).ToListAsync(Ct);
        var compras = await cartoes.ComprasCartao.AsNoTracking().Where(c => c.CartaoId == cartaoId).ToListAsync(Ct);

        var paga = Assert.Single(faturas, f => f.PagaEm is not null);
        Assert.Equal(paga.Total, paga.ValorPago); // nada entrou depois do pagamento
        Assert.All(faturas, f => Assert.Equal(f.Total, lancamentos.Where(l => l.FaturaId == f.Id).Sum(l => l.Valor)));
        Assert.All(faturas.Where(f => f.PagaEm is null).GroupBy(f => f.Competencia), g => Assert.Single(g));
        Assert.Equal(compras.Sum(c => c.Total), faturas.Sum(f => f.Total));
        Assert.Equal(Compras * 3 + 1, lancamentos.Count);
    }
}
