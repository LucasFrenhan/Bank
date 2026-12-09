using System.Net;
using System.Text.Json;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Adiantamento de fatura (specs/026-parcelamento-compras, US4; FR-016 a FR-020; SC-004, SC-005; T059). O relógio começa
/// em 15/05/2027 (ciclo 2027-06, que fecha em 07/06 e vence em 10/06). Os avisos <c>cartoes.fatura-paga</c> do outbox são
/// entregues à bandeira simulada pelo mesmo serviço que o Worker chama (<see cref="AvisosBandeira"/>).
/// </summary>
public class AdiantamentoFaturaTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    /// <summary>Cenários 1 e 2: paga o total sem juros e a compra seguinte vai para a sequência 2, com as mesmas datas.</summary>
    [Fact]
    public async Task Cenarios1e2_AdiantaSemJuros_ECompraSeguinteNaSequencia2()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await ComprarAsync(client, cartao, lojista, 500.00m);
        var saldo = await SaldoAsync(client, cartao.Conta);

        using var resposta = await AdiantarAsync(client, cartao, "2027-06");

        var paga = await LerAsync(resposta, HttpStatusCode.OK);
        Assert.Equal(("Paga", true, 500.00m, 0.00m, 0), (paga.GetProperty("situacao").GetString(), paga.GetProperty("adiantada").GetBoolean(),
            paga.GetProperty("valorPago").GetDecimal(), paga.GetProperty("juros").GetDecimal(), paga.GetProperty("diasAtraso").GetInt32()));
        Assert.Equal(saldo - 500.00m, await SaldoAsync(client, cartao.Conta));
        Assert.Equal([500.00m], await LiberacoesNoOutboxAsync(cartao));

        await ComprarAsync(client, cartao, lojista, 80.00m);

        var lista = await ListarAsync(client, cartao);
        Assert.Equal([("2027-06", 2, 80.00m, false), ("2027-06", 1, 500.00m, true)], lista.Select(f => (f.Competencia, f.Sequencia, f.Total, f.Adiantada)));
        var segunda = await GetOkAsync(client, cartao.Conta.Token, $"{Faturas}/2027-06?sequencia=2");
        var primeira = await FaturaAsync(client, cartao, "2027-06");
        Assert.Equal(
            (primeira.GetProperty("fechamento").GetString(), primeira.GetProperty("vencimento").GetString()),
            (segunda.GetProperty("fechamento").GetString(), segunda.GetProperty("vencimento").GetString()));
        Assert.Equal((500.00m, 1), (primeira.GetProperty("total").GetDecimal(), primeira.GetProperty("lancamentos").GetArrayLength()));
    }

    /// <summary>Cenário 3: sem compra depois do adiantamento, o fechamento não cria outra fatura nem libera a paga.</summary>
    [Fact]
    public async Task Cenario3_FechamentoSemCompraDepois_NaoCriaOutra()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await ComprarAsync(client, cartao, lojista, 120.00m);
        using (var resposta = await AdiantarAsync(client, cartao, "2027-06"))
        {
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        }

        await factory.ProcessarEmAsync(Brasilia(2027, 6, 8, 0, 0, 0));

        await using var cartoes = factory.CriarContextoCartoes();
        var cartaoId = await CartaoIdAsync(cartao);
        var faturas = await cartoes.Faturas.AsNoTracking().Where(f => f.CartaoId == cartaoId).ToListAsync(Ct);
        var unica = Assert.Single(faturas);
        Assert.Equal((1, (DateTimeOffset?)null), (unica.Sequencia, unica.LiberadaEm));
        Assert.Equal("Paga", (await FaturaAsync(client, cartao, "2027-06")).GetProperty("situacao").GetString());
    }

    /// <summary>Cenário 4: a fatura do ciclo atual sem compras não tem o que pagar.</summary>
    [Fact]
    public async Task Cenario4_TotalZero_409()
    {
        var (client, cartao, _) = await PrepararAsync();
        using var _ = client;

        var lista = await ListarAsync(client, cartao);
        using var resposta = await AdiantarAsync(client, cartao, "2027-06");

        Assert.Equal(("sem-valor", false), (Assert.Single(lista).Motivo, Assert.Single(lista).Disponivel));
        await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.Conflict, Tipo("fatura-nao-disponivel"));
    }

    /// <summary>Cenário 5: a repetição com a mesma chave devolve o original, sem novo débito nem nova liberação.</summary>
    [Fact]
    public async Task Cenario5_MesmaChave_SemNovoDebitoNemLiberacao()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await ComprarAsync(client, cartao, lojista, 200.00m);
        var saldo = await SaldoAsync(client, cartao.Conta);
        var chave = Guid.NewGuid();

        using var primeira = await AdiantarAsync(client, cartao, "2027-06", chave: chave);
        using var repetida = await AdiantarAsync(client, cartao, "2027-06", chave: chave);

        Assert.Equal(
            (await LerAsync(primeira, HttpStatusCode.OK)).GetProperty("pagaEm").GetString(),
            (await LerAsync(repetida, HttpStatusCode.OK)).GetProperty("pagaEm").GetString());
        Assert.Equal(saldo - 200.00m, await SaldoAsync(client, cartao.Conta));
        Assert.Equal([200.00m], await LiberacoesNoOutboxAsync(cartao));
    }

    /// <summary>Cenário 6: com a bandeira fora do ar, o pagamento conclui e o aviso fica no outbox para depois.</summary>
    [Fact]
    public async Task Cenario6_BandeiraForaDoAr_PagaEAvisoFicaNoOutbox()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await ComprarAsync(client, cartao, lojista, 150.00m);
        factory.Bandeira.ForaDoAr = true;
        var antes = factory.Bandeira.Recebidas.Count;

        using var resposta = await AdiantarAsync(client, cartao, "2027-06");

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(antes, factory.Bandeira.Recebidas.Count); // o pagamento nunca chama a bandeira
        Assert.Equal([150.00m], await LiberacoesNoOutboxAsync(cartao));
        factory.Bandeira.Normalizar();
        var utilizado = factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Utilizado;
        await EntregarAvisosAsync(cartao);
        Assert.Equal(utilizado - 150.00m, factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Utilizado);
    }

    /// <summary>Cenários 7 e 8 e US3 cenário 5: adianta a parcela 3 de uma compra em 3x; outra compra vai para a sequência 2.</summary>
    [Fact]
    public async Task Cenarios7e8_AdiantaAFuturaDaParcela3_ERestanteMostraAdiantada()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await PagarParceladoAsync(client, cartao, lojista, 300.00m, 3);

        using var resposta = await AdiantarAsync(client, cartao, "2027-08");

        var paga = await LerAsync(resposta, HttpStatusCode.OK);
        Assert.Equal(("Paga", 100.00m, "futura"), (paga.GetProperty("situacao").GetString(), paga.GetProperty("valorPago").GetDecimal(), paga.GetProperty("periodo").GetString()));
        Assert.Equal([100.00m], await LiberacoesNoOutboxAsync(cartao));
        foreach (var competencia in new[] { "2027-06", "2027-07" })
        {
            var fatura = await FaturaAsync(client, cartao, competencia);
            Assert.Equal(("Aberta", 100.00m), (fatura.GetProperty("situacao").GetString(), fatura.GetProperty("total").GetDecimal()));
        }

        var parcela1 = Assert.Single((await FaturaAsync(client, cartao, "2027-06")).GetProperty("lancamentos").EnumerateArray()).GetProperty("restante");
        Assert.Equal((100.00m, 1, 1), (parcela1.GetProperty("valor").GetDecimal(), parcela1.GetProperty("parcelas").GetInt32(), parcela1.GetProperty("parcelasAdiantadas").GetInt32()));

        await PagarParceladoAsync(client, cartao, lojista, 120.00m, 3);

        var agosto = (await ListarAsync(client, cartao)).Where(f => f.Competencia == "2027-08").ToList();
        Assert.Equal([(2, 40.00m, false), (1, 100.00m, true)], agosto.Select(f => (f.Sequencia, f.Total, f.Adiantada)));
    }

    /// <summary>Cenário 9 e FR-016a: com fatura vencida, o adiantamento é recusado e a lista mostra o motivo.</summary>
    [Fact]
    public async Task Cenario9_ComVencida_422_EDepoisDePagarAVencidaPermite()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await ComprarAsync(client, cartao, lojista, 90.00m);
        await factory.ProcessarEmAsync(Brasilia(2027, 6, 8, 0, 0, 0));
        factory.Relogio.Agora = Brasilia(2027, 6, 21, 10);
        await ComprarAsync(client, cartao, lojista, 60.00m); // ciclo 2027-07, aberto
        var saldo = await SaldoAsync(client, cartao.Conta);

        using var recusado = await AdiantarAsync(client, cartao, "2027-07");

        var problema = await LerAsync(recusado, HttpStatusCode.UnprocessableEntity);
        Assert.Equal(
            (Tipo("fatura-vencida-pendente"), "Fatura vencida pendente", "Pague a fatura vencida antes de adiantar outra fatura."),
            (problema.GetProperty("type").GetString(), problema.GetProperty("title").GetString(), problema.GetProperty("detail").GetString()));
        Assert.Equal(saldo, await SaldoAsync(client, cartao.Conta));
        Assert.Empty(await LiberacoesNoOutboxAsync(cartao));
        var julho = (await ListarAsync(client, cartao)).Single(f => f.Competencia == "2027-07");
        Assert.Equal((false, "fatura-vencida-pendente"), (julho.Disponivel, julho.Motivo));
        Assert.Equal("fatura-vencida-pendente", (await FaturaAsync(client, cartao, "2027-07")).GetProperty("adiantamento").GetProperty("motivo").GetString());

        using (var vencida = await PagarFaturaAsync(client, cartao, "2027-06"))
        {
            Assert.Equal(HttpStatusCode.OK, vencida.StatusCode);
        }

        Assert.Equal((true, null), ((await ListarAsync(client, cartao)).Single(f => f.Competencia == "2027-07") is var f ? (f.Disponivel, f.Motivo) : default));
        using var permitido = await AdiantarAsync(client, cartao, "2027-07");
        Assert.Equal(HttpStatusCode.OK, permitido.StatusCode);
    }

    [Fact]
    public async Task SemSaldo_422_SemDebitoNemEvento_EFaturaContinuaAberta()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        var outra = await NoHorarioRealAsync(factory, () => CriarPfAsync(client));
        using (var transferencia = await NoHorarioRealAsync(factory, () => TransferirAsync(client, cartao.Conta, outra.Documento, 1000.00m)))
        {
            Assert.Equal(HttpStatusCode.Created, transferencia.StatusCode);
        }

        await ComprarAsync(client, cartao, lojista, 4500.00m);
        var saldo = await SaldoAsync(client, cartao.Conta);

        using var resposta = await AdiantarAsync(client, cartao, "2027-06");

        await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.UnprocessableEntity, Tipo("saldo-insuficiente"));
        Assert.Equal(saldo, await SaldoAsync(client, cartao.Conta));
        Assert.Empty(await LiberacoesNoOutboxAsync(cartao));
        Assert.Equal("Aberta", (await FaturaAsync(client, cartao, "2027-06")).GetProperty("situacao").GetString());
    }

    /// <summary>
    /// SC-005: o limite disponível sobe exatamente o valor pago quando a bandeira aplica o aviso. FR-019: a fatura de
    /// sequência 2 passa por liberação, vencimento com juros, aviso de inadimplência e pagamento como qualquer outra.
    /// </summary>
    [Fact]
    public async Task Sequencia2_CicloCompleto_ELimiteSobeOValorPago()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await ComprarAsync(client, cartao, lojista, 500.00m);
        var limite = await LimiteDisponivelAsync(client, cartao);
        using (var adiantamento = await AdiantarAsync(client, cartao, "2027-06"))
        {
            Assert.Equal(HttpStatusCode.OK, adiantamento.StatusCode);
        }

        await EntregarAvisosAsync(cartao);
        Assert.Equal(limite + 500.00m, await LimiteDisponivelAsync(client, cartao));

        await ComprarAsync(client, cartao, lojista, 80.00m);
        await factory.ProcessarEmAsync(Brasilia(2027, 6, 8, 0, 0, 0));
        Assert.Equal("Disponivel", (await GetOkAsync(client, cartao.Conta.Token, $"{Faturas}/2027-06?sequencia=2")).GetProperty("situacao").GetString());

        await factory.ProcessarEmAsync(Brasilia(2027, 6, 15, 0, 0, 0));
        factory.Relogio.Agora = Brasilia(2027, 6, 15, 10);
        var vencida = await GetOkAsync(client, cartao.Conta.Token, $"{Faturas}/2027-06?sequencia=2");
        Assert.Equal("Vencida", vencida.GetProperty("situacao").GetString());
        Assert.True(vencida.GetProperty("juros").GetDecimal() > 0);
        var segundaId = await FaturaIdAsync(cartao, 2);
        await using (var contexto = factory.CriarContexto())
        {
            var avisos = await contexto.EventosOutbox.AsNoTracking().Where(e => e.Tipo == "cartoes.fatura-vencida").ToListAsync(Ct);
            Assert.Single(avisos, e => e.Payload.Contains(segundaId.ToString(), StringComparison.Ordinal));
        }

        using var paga = await PostAsync(client, cartao.Conta.Token, $"{Faturas}/2027-06/pagar?sequencia=2", chave: Guid.NewGuid());
        var corpo = await LerAsync(paga, HttpStatusCode.OK);
        Assert.Equal(("Paga", false, 2), (corpo.GetProperty("situacao").GetString(), corpo.GetProperty("adiantada").GetBoolean(), corpo.GetProperty("sequencia").GetInt32()));
        Assert.True(corpo.GetProperty("valorPago").GetDecimal() > 80.00m);
        Assert.Equal([500.00m, 80.00m], await LiberacoesNoOutboxAsync(cartao)); // juros de atraso não liberam limite
    }

    /// <summary>
    /// SC-004 e SC-005 (T061): as liberações das faturas de uma compra parcelada, com uma parcela em fatura de sequência 2 e
    /// outra adiantada, somam o total da compra, e a bandeira termina sem limite utilizado.
    /// </summary>
    [Fact]
    public async Task SomaDasLiberacoes_IgualAoTotalDaCompra()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        await ComprarAsync(client, cartao, lojista, 50.00m);
        (await AdiantarAsync(client, cartao, "2027-06")).Dispose(); // a parcela 1 vai para a sequência 2
        await PagarParceladoAsync(client, cartao, lojista, 1000.00m, 14); // total 1.040,00
        (await AdiantarAsync(client, cartao, "2028-07")).Dispose(); // a parcela 14, adiantada

        for (var mes = 0; mes < 13; mes++)
        {
            var competencia = new DateOnly(2027, 6, 1).AddMonths(mes);
            for (var dia = 8; dia <= 12; dia++) // a rotina não roda em dia não útil
            {
                await factory.ProcessarEmAsync(Brasilia(competencia.Year, competencia.Month, dia, 0, 0, 0));
            }

            factory.Relogio.Agora = Brasilia(competencia.Year, competencia.Month, 12, 10);
            var sequencia = mes == 0 ? 2 : 1;
            using var paga = await PostAsync(client, cartao.Conta.Token, $"{Faturas}/{competencia:yyyy-MM}/pagar?sequencia={sequencia}", chave: Guid.NewGuid());
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        Assert.Equal(1040.00m + 50.00m, (await LiberacoesNoOutboxAsync(cartao)).Sum());
        await EntregarAvisosAsync(cartao);
        Assert.Equal(0.00m, factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Utilizado);
    }

    private async Task<(HttpClient Client, CartaoTeste Cartao, ContaTeste Lojista)> PrepararAsync()
    {
        var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 5000m);
        var lojista = await CriarLojistaAsync(factory, client);
        factory.Relogio.Agora = Brasilia(2027, 5, 15, 10);
        return (client, cartao, lojista);
    }

    private static Task<HttpResponseMessage> AdiantarAsync(HttpClient client, CartaoTeste cartao, string competencia, Guid? chave = null) =>
        PagarFaturaAsync(client, cartao, competencia, chave);

    private static async Task PagarParceladoAsync(HttpClient client, CartaoTeste cartao, ContaTeste lojista, decimal valor, int parcelas)
    {
        var cobranca = await EmitirAsync(client, lojista, valor);
        using var resposta = await PagarAsync(client, cartao, cobranca, corpo: new
        {
            nomeTitularCartao = "LUCAS SILVA", numeroCartao = cartao.Numero, validade = cartao.Validade, cvv = cartao.Cvv, parcelas,
        });
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    private static async Task<List<(string Competencia, int Sequencia, decimal Total, bool Adiantada, bool Disponivel, string? Motivo)>> ListarAsync(
        HttpClient client, CartaoTeste cartao) =>
        [.. (await GetOkAsync(client, cartao.Conta.Token, $"{Faturas}?tamanhoPagina=50")).GetProperty("itens").EnumerateArray().Select(f => (
            f.GetProperty("competencia").GetString()!,
            f.GetProperty("sequencia").GetInt32(),
            f.GetProperty("total").GetDecimal(),
            f.GetProperty("adiantada").GetBoolean(),
            f.GetProperty("adiantamento").GetProperty("disponivel").GetBoolean(),
            f.GetProperty("adiantamento").GetProperty("motivo").GetString()))];

    private static async Task<JsonElement> LerAsync(HttpResponseMessage resposta, HttpStatusCode status)
    {
        var texto = await resposta.Content.ReadAsStringAsync(Ct);
        Assert.True(status == resposta.StatusCode, texto);
        return JsonDocument.Parse(texto).RootElement;
    }

    private async Task<CartaoId> CartaoIdAsync(CartaoTeste cartao)
    {
        await using var cartoes = factory.CriarContextoCartoes();
        var usuario = Bank.Modulos.Identidade.Contratos.UsuarioId.De(cartao.Conta.UsuarioId);
        return (await cartoes.Cartoes.AsNoTracking().SingleAsync(c => c.UsuarioId == usuario, Ct)).Id;
    }

    private async Task<Guid> FaturaIdAsync(CartaoTeste cartao, short sequencia)
    {
        var cartaoId = await CartaoIdAsync(cartao);
        await using var cartoes = factory.CriarContextoCartoes();
        return (await cartoes.Faturas.AsNoTracking().SingleAsync(f => f.CartaoId == cartaoId && f.Sequencia == sequencia, Ct)).Id.Valor;
    }

    /// <summary>Eventos <c>cartoes.fatura-paga</c> do cartão no outbox, na ordem de gravação.</summary>
    private async Task<List<JsonElement>> AvisosDePagamentoAsync(CartaoTeste cartao)
    {
        var cartaoId = (await CartaoIdAsync(cartao)).Valor.ToString();
        await using var contexto = factory.CriarContexto();
        var eventos = await contexto.EventosOutbox.AsNoTracking().Where(e => e.Tipo == "cartoes.fatura-paga").ToListAsync(Ct);
        return [.. eventos.Where(e => e.Payload.Contains(cartaoId, StringComparison.Ordinal)).OrderBy(e => e.OcorridoEm).Select(e => JsonDocument.Parse(e.Payload).RootElement)];
    }

    private async Task<List<decimal>> LiberacoesNoOutboxAsync(CartaoTeste cartao) =>
        [.. (await AvisosDePagamentoAsync(cartao)).Select(e => e.GetProperty("valorLiberado").GetDecimal())];

    /// <summary>
    /// Entrega os avisos de pagamento como o consumidor do Worker (<see cref="AvisosBandeira"/> é registrado só nele): numa
    /// unidade de trabalho, idempotente na bandeira.
    /// </summary>
    private async Task EntregarAvisosAsync(CartaoTeste cartao)
    {
        foreach (var evento in await AvisosDePagamentoAsync(cartao))
        {
            await using var escopo = factory.Services.CreateAsyncScope();
            var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeCartoes>();
            await unidade.IniciarAsync(Ct);
            await ActivatorUtilities.CreateInstance<AvisosBandeira>(escopo.ServiceProvider).InformarPagamentoFaturaAsync(
                new FaturaPagaNoBank(
                    CartaoId.De(evento.GetProperty("cartaoId").GetGuid()),
                    CartaoBandeiraId.De(evento.GetProperty("cartaoBandeiraId").GetGuid()),
                    FaturaId.De(evento.GetProperty("faturaId").GetGuid()),
                    evento.GetProperty("valorLiberado").GetDecimal()),
                Ct);
            await unidade.ConfirmarAsync(Ct);
        }
    }
}
