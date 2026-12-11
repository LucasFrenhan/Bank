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
/// Pagamento parcial pela API (specs/027-pagamento-parcial-estorno, US1; quickstart §2; T023). A compra de R$ 1.000,00 em
/// 15/05/2027 cai na competência 2027-06 (fecha em 07/06, liberada em 08/06, vence em 10/06). Os avisos
/// <c>cartoes.fatura-paga</c> são entregues à bandeira simulada pelo serviço que o Worker chama.
/// </summary>
public class PagamentoParcialFaturaTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Quickstart2_MinimoSimulacaoPagamentoEFaturaSeguinte()
    {
        var (client, cartao) = await ComFaturaLiberadaAsync(1000.00m);
        using var _ = client;
        var saldo = await SaldoAsync(client, cartao.Conta);

        // 1. Mínimo.
        Assert.Equal(300.00m, (await FaturaAsync(client, cartao, "2027-06")).GetProperty("pagamentoMinimo").GetDecimal());

        // 2. Abaixo do mínimo e acima do total: 400 no campo valor, sem débito.
        foreach (var invalido in new[] { 299.99m, 1000.01m })
        {
            using var recusado = await PagarAsync(client, cartao, invalido);
            var problema = await ApiBank.AssertProblemaAsync(recusado, HttpStatusCode.BadRequest);
            Assert.True(problema.GetProperty("errors").TryGetProperty("valor", out var _campo), problema.GetRawText());
        }

        Assert.Equal(saldo, await SaldoAsync(client, cartao.Conta));

        // 3. Simulação.
        var simulacao = await GetOkAsync(client, cartao.Conta.Token, $"{Faturas}/2027-06/simulacao-pagamento?valor=300");
        Assert.Equal((300.00m, 1000.00m, 700.00m, 15.00m, 105.00m, "2027-07"), (
            simulacao.GetProperty("valor").GetDecimal(), simulacao.GetProperty("valorAPagar").GetDecimal(), simulacao.GetProperty("restante").GetDecimal(),
            simulacao.GetProperty("taxaJurosPercentual").GetDecimal(), simulacao.GetProperty("juros").GetDecimal(), simulacao.GetProperty("competenciaDestino").GetString()));

        // 4. Paga 300: fatura paga parcialmente, saldo anterior e juros na seguinte, limite +300.
        var chave = Guid.NewGuid();
        using (var paga = await PagarAsync(client, cartao, 300.00m, chave))
        {
            var json = await LerAsync(paga, HttpStatusCode.OK);
            Assert.Equal(("Paga", true, 300.00m), (json.GetProperty("situacao").GetString(), json.GetProperty("pagamentoParcial").GetBoolean(), json.GetProperty("valorPago").GetDecimal()));
        }

        Assert.Equal(saldo - 300.00m, await SaldoAsync(client, cartao.Conta));
        var seguinte = await FaturaAsync(client, cartao, "2027-07");
        var lancamentos = seguinte.GetProperty("lancamentos").EnumerateArray()
            .Select(l => (Tipo: l.GetProperty("tipo").GetString(), Valor: l.GetProperty("valor").GetDecimal(), Estabelecimento: l.GetProperty("estabelecimento").GetString(),
                Taxa: l.GetProperty("taxaPercentual").ValueKind == JsonValueKind.Null ? (decimal?)null : l.GetProperty("taxaPercentual").GetDecimal()))
            .OrderBy(l => l.Tipo, StringComparer.Ordinal).ToList();
        Assert.Equal([("JurosSaldoAnterior", 105.00m, "One Bank", (decimal?)15.00m), ("SaldoAnterior", 700.00m, "One Bank", (decimal?)null)], lancamentos);
        Assert.Equal(805.00m, seguinte.GetProperty("total").GetDecimal());
        var utilizado = factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Utilizado;
        await EntregarAvisosAsync(cartao);
        Assert.Equal(utilizado - 300.00m, factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Utilizado);

        // 5. Mesma chave: mesma resposta, sem novo débito; com outro valor, 409.
        using (var repetida = await PagarAsync(client, cartao, 300.00m, chave))
        {
            Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        }

        using (var divergente = await PagarAsync(client, cartao, 400.00m, chave))
        {
            await ApiBank.AssertProblemaAsync(divergente, HttpStatusCode.Conflict, Tipo("idempotencia-divergente"));
        }

        Assert.Equal(saldo - 300.00m, await SaldoAsync(client, cartao.Conta));
        Assert.Equal(0m, await DiferencaSaldoRazaoAsync(factory, cartao.Conta.CarteiraId));
    }

    /// <summary>US1 cenários 7 a 9: na fatura com saldo anterior, os juros são quitados primeiro; pagar o total devolve o principal.</summary>
    [Fact]
    public async Task FaturaComSaldoAnterior_JurosQuitadosPrimeiro_EOTotalDevolveTodoOLimite()
    {
        var (client, cartao) = await ComFaturaLiberadaAsync(1000.00m);
        using var _ = client;
        using (var parcial = await PagarAsync(client, cartao, 300.00m))
        {
            Assert.Equal(HttpStatusCode.OK, parcial.StatusCode);
        }

        await factory.ProcessarEmAsync(Brasilia(2027, 7, 8, 0, 0, 0));
        factory.Relogio.Agora = Brasilia(2027, 7, 9, 10);
        Assert.Equal(241.50m, (await FaturaAsync(client, cartao, "2027-07")).GetProperty("pagamentoMinimo").GetDecimal());

        using (var total = await PostAsync(client, cartao.Conta.Token, $"{Faturas}/2027-07/pagar", chave: Guid.NewGuid()))
        {
            Assert.Equal(HttpStatusCode.OK, total.StatusCode);
        }

        Assert.Equal([300.00m, 700.00m], await LiberacoesNoOutboxAsync(cartao));
        await EntregarAvisosAsync(cartao);
        Assert.Equal(0.00m, factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Utilizado);
    }

    /// <summary>US1 cenário 5: paga parcialmente no prazo, não vence nem gera inadimplência no dia seguinte ao vencimento.</summary>
    [Fact]
    public async Task PagaParcialmente_NaoVence_NemGeraInadimplencia()
    {
        var (client, cartao) = await ComFaturaLiberadaAsync(1000.00m);
        using var _ = client;
        using (var parcial = await PagarAsync(client, cartao, 300.00m))
        {
            Assert.Equal(HttpStatusCode.OK, parcial.StatusCode);
        }

        await factory.ProcessarEmAsync(Brasilia(2027, 6, 11, 0, 0, 0));
        await factory.ProcessarEmAsync(Brasilia(2027, 6, 12, 0, 0, 0));

        Assert.Equal("Paga", (await FaturaAsync(client, cartao, "2027-06")).GetProperty("situacao").GetString());
        var cartaoId = (await CartaoIdAsync(cartao)).Valor.ToString();
        await using var contexto = factory.CriarContexto();
        var vencidas = await contexto.EventosOutbox.AsNoTracking().Where(e => e.Tipo == "cartoes.fatura-vencida").ToListAsync(Ct);
        Assert.DoesNotContain(vencidas, e => e.Payload.Contains(cartaoId, StringComparison.Ordinal));
    }

    /// <summary>US1 cenários 10 e 11: vencida, o mínimo conta os juros de atraso, que são quitados primeiro.</summary>
    [Fact]
    public async Task Vencida_MinimoComJurosDeAtraso_QuitadosPrimeiro()
    {
        var (client, cartao) = await ComFaturaLiberadaAsync(1000.00m);
        using var _ = client;
        factory.Relogio.Agora = Brasilia(2027, 6, 14, 10); // 4 dias de atraso: 20,00 de juros

        var vencida = await FaturaAsync(client, cartao, "2027-06");
        Assert.Equal((1020.00m, 306.00m), (vencida.GetProperty("valorAPagar").GetDecimal(), vencida.GetProperty("pagamentoMinimo").GetDecimal()));
        using (var parcial = await PagarAsync(client, cartao, 306.00m))
        {
            Assert.Equal(HttpStatusCode.OK, parcial.StatusCode);
        }

        Assert.Equal([286.00m], await LiberacoesNoOutboxAsync(cartao));
        var seguinte = await FaturaAsync(client, cartao, "2027-07");
        Assert.Equal(821.10m, seguinte.GetProperty("total").GetDecimal()); // 714 + 107,10
    }

    [Fact]
    public async Task Simulacao_401_403_404_E409()
    {
        using var cliente = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, cliente);
        var semCartao = await CriarPfAsync(cliente);
        var (client, cartao) = await ComFaturaLiberadaAsync(100.00m);
        using var _ = client;

        using (var anonimo = await client.GetAsync(new Uri($"{Faturas}/2027-06/simulacao-pagamento?valor=30", UriKind.Relative), Ct))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        using (var pj = await GetComTokenAsync(client, lojista.Token, $"{Faturas}/2027-06/simulacao-pagamento?valor=30"))
        {
            await ApiBank.AssertProblemaAsync(pj, HttpStatusCode.Forbidden);
        }

        using (var nenhum = await GetComTokenAsync(client, semCartao.Token, $"{Faturas}/2027-06/simulacao-pagamento?valor=30"))
        {
            await ApiBank.AssertProblemaAsync(nenhum, HttpStatusCode.NotFound, Tipo("cartao-nao-encontrado"));
        }

        using (var aberta = await GetComTokenAsync(client, cartao.Conta.Token, $"{Faturas}/2027-07/simulacao-pagamento?valor=30"))
        {
            await ApiBank.AssertProblemaAsync(aberta, HttpStatusCode.Conflict, Tipo("fatura-nao-disponivel"));
        }
    }

    private async Task<(HttpClient Client, CartaoTeste Cartao)> ComFaturaLiberadaAsync(decimal valor)
    {
        var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 5000m);
        var lojista = await CriarLojistaAsync(factory, client);
        factory.Relogio.Agora = Brasilia(2027, 5, 15, 10);
        await ComprarAsync(client, cartao, lojista, valor);
        await factory.ProcessarEmAsync(Brasilia(2027, 6, 8, 0, 0, 0));
        factory.Relogio.Agora = Brasilia(2027, 6, 9, 10);
        Assert.Equal("Disponivel", (await FaturaAsync(client, cartao, "2027-06")).GetProperty("situacao").GetString());
        return (client, cartao);
    }

    private static Task<HttpResponseMessage> PagarAsync(HttpClient client, CartaoTeste cartao, decimal valor, Guid? chave = null) =>
        PostAsync(client, cartao.Conta.Token, $"{Faturas}/2027-06/pagar", new { valor }, chave ?? Guid.NewGuid());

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

    private async Task<List<JsonElement>> AvisosDePagamentoAsync(CartaoTeste cartao)
    {
        var cartaoId = (await CartaoIdAsync(cartao)).Valor.ToString();
        await using var contexto = factory.CriarContexto();
        var eventos = await contexto.EventosOutbox.AsNoTracking().Where(e => e.Tipo == "cartoes.fatura-paga").ToListAsync(Ct);
        return [.. eventos.Where(e => e.Payload.Contains(cartaoId, StringComparison.Ordinal)).OrderBy(e => e.OcorridoEm).Select(e => JsonDocument.Parse(e.Payload).RootElement)];
    }

    private async Task<List<decimal>> LiberacoesNoOutboxAsync(CartaoTeste cartao) =>
        [.. (await AvisosDePagamentoAsync(cartao)).Select(e => e.GetProperty("valorLiberado").GetDecimal())];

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
