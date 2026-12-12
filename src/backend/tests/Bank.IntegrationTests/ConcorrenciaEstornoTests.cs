using System.Net;
using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Estorno concorrente (specs/027-pagamento-parcial-estorno, FR-014, FR-023; research R11; T061): o bloqueio da cobrança e
/// o do cartão serializam pedido, decisão e pagamento de fatura, na ordem cobrança → recebível → cartão → carteira, sem
/// deadlock; uma fatura paga nunca muda e o estorno é aplicado uma vez só.
/// </summary>
public class ConcorrenciaEstornoTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private const int Repeticoes = 50;

    private readonly WorkerDeEstornos _worker = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Pagar a fatura enquanto o estorno de uma compra dela é aplicado: ou o estorno abate e paga-se o resto, ou paga-se tudo
    /// e o estorno vira crédito na seguinte. Nos dois casos o pago menos o crédito é o valor da compra que ficou.
    /// </summary>
    [Fact]
    public async Task PagarFatura_AplicarEstorno_Serializados_FaturaPagaNaoMuda()
    {
        using var compra = await _worker.ComprarAsync(200.00m, Brasilia(2027, 5, 15, 10));
        await ComprarAsync(compra.Client, compra.Cartao, compra.Lojista, 300.00m);
        factory.Bandeira.ConfirmarTodas();
        await factory.ProcessarEmAsync(Brasilia(2027, 6, 8, 0, 0, 0));
        factory.Relogio.Agora = Brasilia(2027, 6, 9, 10);

        var pedido = await WorkerDeEstornos.PedirOkAsync(compra);
        await _worker.EntregarPedidosAsync();
        factory.Bandeira.Decidir(_worker.NaBandeira(pedido).Id, aprovado: true);

        var pagamento = PagarFaturaAsync(compra.Client, compra.Cartao, "2027-06");
        await Task.WhenAll(pagamento, _worker.ReceberAvisosAsync());
        using (var paga = await pagamento)
        {
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        Assert.Equal("Aprovado", (await WorkerDeEstornos.CobrancaAsync(compra)).GetProperty("estorno").GetProperty("estado").GetString());
        var junho = await FaturaAsync(compra.Client, compra.Cartao, "2027-06");
        var julho = await FaturaAsync(compra.Client, compra.Cartao, "2027-07");
        Assert.Equal("Paga", junho.GetProperty("situacao").GetString());
        Assert.Equal(300.00m, junho.GetProperty("valorPago").GetDecimal() - julho.GetProperty("creditoDisponivel").GetDecimal());

        await using var cartoes = factory.CriarContextoCartoes();
        var usuario = Bank.Modulos.Identidade.Contratos.UsuarioId.De(compra.Cartao.Conta.UsuarioId);
        var cartaoId = (await cartoes.Cartoes.AsNoTracking().SingleAsync(c => c.UsuarioId == usuario, Ct)).Id;
        var faturas = await cartoes.Faturas.AsNoTracking().Where(f => f.CartaoId == cartaoId).ToListAsync(Ct);
        var paga2 = Assert.Single(faturas, f => f.PagaEm is not null);
        var lancamentos = await cartoes.LancamentosFatura.AsNoTracking().Where(l => l.FaturaId == paga2.Id).ToListAsync(Ct);
        Assert.Equal(paga2.Total, lancamentos.Sum(l => l.Valor)); // nada entrou na fatura depois do pagamento
        Assert.Equal(paga2.Total, paga2.ValorPago);
    }

    /// <summary>
    /// Novo pedido enquanto chega a aprovação tardia do expirado: um só estorno termina aprovado, abatido uma vez, e o outro
    /// pedido ou é recusado (cobrança já estornada) ou é o aprovado.
    /// </summary>
    [Fact]
    public async Task NovoPedido_AprovacaoTardiaDoExpirado_UmSoAprovado_AbatidoUmaVez()
    {
        using var compra = await _worker.ComprarAsync(150.00m, Brasilia(2027, 5, 15, 10));
        factory.Relogio.Agora = Brasilia(2027, 5, 16, 10);
        var primeiro = await WorkerDeEstornos.PedirOkAsync(compra);
        await _worker.EntregarPedidosAsync();
        var naBandeira = _worker.NaBandeira(primeiro);
        factory.Relogio.Agora = Brasilia(2027, 5, 18, 10, 0, 1);
        Assert.True(await _worker.ExpirarAsync() >= 1);

        factory.Bandeira.Decidir(naBandeira.Id, aprovado: true);
        var novo = WorkerDeEstornos.PedirAsync(compra);
        await Task.WhenAll(novo, _worker.ReceberAvisosAsync());
        using var resposta = await novo;
        Assert.True(resposta.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.Conflict, await resposta.Content.ReadAsStringAsync(Ct));

        if (resposta.StatusCode == HttpStatusCode.Accepted)
        {
            // O novo pedido entrou antes: a aprovação vale para ele, o estorno em andamento.
            await _worker.ReceberAvisosAsync();
        }

        await using var cartoes = factory.CriarContextoCartoes();
        var referencia = Bank.Modulos.Cartoes.Contratos.ReferenciaCobranca.De(compra.Cobranca);
        var estados = await cartoes.Estornos.AsNoTracking().Where(e => e.CobrancaId == referencia).Select(e => e.Estado).ToListAsync(Ct);
        Assert.Single(estados, SituacaoEstorno.Aprovado);
        Assert.DoesNotContain(SituacaoEstorno.AguardandoBandeira, estados);
        Assert.Equal(0.00m, (await FaturaAsync(compra.Client, compra.Cartao, "2027-06")).GetProperty("total").GetDecimal());
        Assert.Equal("Cancelado", (await RecebivelDaCobrancaAsync(compra.Client, compra.Lojista, compra.Cobranca)).GetProperty("situacao").GetString());
    }

    /// <summary>Dois pedidos simultâneos com chaves diferentes, 50 vezes: um aceito, o outro estorno-ja-existente, sem deadlock.</summary>
    [Fact]
    public async Task DoisPedidosSimultaneos_UmAceito_OutroEstornoJaExistente_SemDeadlock()
    {
        using var compra = await _worker.ComprarAsync(10.00m, Brasilia(2027, 5, 15, 10));
        var cobrancas = new List<Guid> { compra.Cobranca };
        for (var i = 1; i < Repeticoes; i++)
        {
            cobrancas.Add(await ComprarAsync(compra.Client, compra.Cartao, compra.Lojista, 10.00m));
        }

        factory.Bandeira.ConfirmarTodas();
        factory.Relogio.Agora = Brasilia(2027, 5, 16, 10);
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        prazo.CancelAfter(TimeSpan.FromMinutes(2));

        foreach (var cobranca in cobrancas)
        {
            var respostas = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
                PostAsync(compra.Client, compra.Lojista.Token, $"{Cobrancas}/{cobranca}/estorno", chave: Guid.NewGuid()))).WaitAsync(prazo.Token);
            try
            {
                Assert.Single(respostas, r => r.StatusCode == HttpStatusCode.Accepted);
                var recusada = Assert.Single(respostas, r => r.StatusCode != HttpStatusCode.Accepted);
                await ApiBank.AssertProblemaAsync(recusada, HttpStatusCode.Conflict, Tipo("estorno-ja-existente"));
            }
            finally
            {
                foreach (var resposta in respostas)
                {
                    resposta.Dispose();
                }
            }
        }

        Assert.Equal(0m, await SaldoAsync(compra.Client, compra.Lojista)); // pendentes: nada debitado, só suspensos
    }
}
