using System.Net;
using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Estorno iniciado pela bandeira e dívida do cobrador pela API (specs/027-pagamento-parcial-estorno, US3; quickstart §4;
/// T088): o estorno da compra antecipada debita o saldo e registra a dívida do resto, que os créditos seguintes quitam em
/// ordem; o estorno de compra em fatura paga vira crédito. PJ não transfere: o passo 1 (saldo de R$ 50,00) usa um débito
/// direto pelo contrato de Contas. As credenciais da bandeira (cenário 4) são testadas na suíte
/// dela (EstornosTests.ChaveDeUmLado_NaoValeNoOutro_401).
/// </summary>
public class EstornoBandeiraTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private readonly WorkerDeEstornos _worker = new(factory);

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Quickstart4_DividaDe146_QuitadaPorCreditosEmOrdem_Saldo34()
    {
        using var compra = await _worker.ComprarAsync(200.00m, Brasilia(2027, 5, 15, 10));
        factory.Relogio.Agora = Brasilia(2027, 5, 16, 10);
        var recebivel = await RecebivelDaCobrancaAsync(compra.Client, compra.Lojista, compra.Cobranca);
        using (var antecipado = await AnteciparAsync(compra.Client, compra.Lojista, recebivel.GetProperty("recebivelId").GetGuid()))
        {
            Assert.Equal(HttpStatusCode.OK, antecipado.StatusCode);
        }

        var pf = compra.Cartao.Conta;
        await GastarAsync(compra.Lojista, 146.00m); // PJ não transfere: o gasto entra direto pelo contrato de Contas
        Assert.Equal(50.00m, await SaldoAsync(compra.Client, compra.Lojista));

        // 2. Estorno pela bandeira: debita os 50 e registra a dívida de 146.
        factory.Bandeira.EstornarPelaBandeira(AutorizacaoDe(compra));
        await _worker.ReceberAvisosAsync();
        Assert.Equal((0.00m, 146.00m), await CarteiraAsync(compra.Client, compra.Lojista));
        Assert.Equal("Bandeira", (await WorkerDeEstornos.CobrancaAsync(compra)).GetProperty("estorno").GetProperty("origem").GetString());

        // 3. Créditos quitam a dívida antes de virar saldo.
        await TransferirOkAsync(compra.Client, pf, compra.Lojista, 100.00m);
        Assert.Equal((0.00m, 46.00m), await CarteiraAsync(compra.Client, compra.Lojista));
        await TransferirOkAsync(compra.Client, pf, compra.Lojista, 80.00m);
        Assert.Equal((34.00m, 0.00m), await CarteiraAsync(compra.Client, compra.Lojista));

        var tipos = (await GetOkAsync(compra.Client, compra.Lojista.Token, "/api/v1/transferencias/extrato?tamanhoPagina=50"))
            .GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("tipo").GetString()).ToList();
        Assert.Contains("EstornoCompra", tipos);
        Assert.Equal(2, tipos.Count(t => t == "QuitacaoDivida"));
        Assert.Equal(0m, await DiferencaSaldoRazaoAsync(factory, compra.Lojista.CarteiraId));
    }

    [Fact]
    public async Task CompraEmFaturaPaga_EstornoDaBandeira_ViraCredito_SemDividaComRecebivelPendente()
    {
        using var compra = await _worker.ComprarAsync(250.00m, Brasilia(2027, 5, 15, 10));
        await factory.ProcessarEmAsync(Brasilia(2027, 6, 8, 0, 0, 0));
        factory.Relogio.Agora = Brasilia(2027, 6, 9, 10);
        using (var paga = await PagarFaturaAsync(compra.Client, compra.Cartao, "2027-06"))
        {
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        factory.Bandeira.EstornarPelaBandeira(AutorizacaoDe(compra));
        await _worker.ReceberAvisosAsync();

        Assert.Equal(250.00m, (await FaturaAsync(compra.Client, compra.Cartao, "2027-07")).GetProperty("creditoDisponivel").GetDecimal());
        Assert.Equal("Paga", (await FaturaAsync(compra.Client, compra.Cartao, "2027-06")).GetProperty("situacao").GetString());
        Assert.Equal((0.00m, 0.00m), await CarteiraAsync(compra.Client, compra.Lojista));
        Assert.Equal("Cancelado", (await RecebivelDaCobrancaAsync(compra.Client, compra.Lojista, compra.Cobranca)).GetProperty("situacao").GetString());
    }

    private Guid AutorizacaoDe(CompraComCartao compra)
    {
        var cartao = factory.Bandeira.CartaoPorNumero(compra.Cartao.Numero)!;
        return factory.Bandeira.Autorizacoes().Single(a => a.CartaoId == cartao.Id).Id;
    }

    private async Task GastarAsync(ContaTeste conta, decimal valor)
    {
        await using var escopo = factory.CriarEscopo();
        var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>();
        await unidade.IniciarAsync(TestContext.Current.CancellationToken);
        var debito = await escopo.ServiceProvider.GetRequiredService<IMovimentacaoContas>().DebitarAsync(
            new Movimentacao(CarteiraId.De(conta.CarteiraId), valor, TipoLancamento.PagamentoFatura, OrigemId.De(Guid.CreateVersion7()), "gasto", factory.Relogio.GetUtcNow()),
            TestContext.Current.CancellationToken);
        Assert.True(debito.Sucesso);
        Assert.True((await unidade.ConfirmarAsync(TestContext.Current.CancellationToken)).Sucesso);
    }

    private static async Task TransferirOkAsync(HttpClient client, ContaTeste de, ContaTeste para, decimal valor)
    {
        using var resposta = await TransferirAsync(client, de, para.Documento, valor);
        Assert.True(resposta.StatusCode == HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<(decimal Saldo, decimal Divida)> CarteiraAsync(HttpClient client, ContaTeste conta)
    {
        var carteira = await GetOkAsync(client, conta.Token, "/api/v1/carteiras/minha");
        return (carteira.GetProperty("saldo").GetDecimal(), carteira.GetProperty("dividaEmAberto").GetDecimal());
    }
}
