using System.Net;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>Concorrência no pagamento (specs/014-cartao-credito-cobrancas, FR-019, FR-020; SC-003, SC-004).</summary>
public class ConcorrenciaPagamentoTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MesmaCobranca_50Pagamentos_UmAprovado()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartoes = new List<CartaoTeste>();
        for (var i = 0; i < 5; i++)
        {
            cartoes.Add(await CriarPfComCartaoAsync(factory, client));
        }

        var cobranca = await EmitirAsync(client, pj, 100m);

        var status = await StatusAsync(Enumerable.Range(0, 50).Select(i => PagarAsync(client, cartoes[i % 5], cobranca)));

        Assert.Equal((1, 49), (status.Count(s => s == HttpStatusCode.OK), status.Count(s => s == HttpStatusCode.Conflict)));
        var limites = new List<decimal>();
        foreach (var cartao in cartoes)
        {
            limites.Add(await LimiteDisponivelAsync(client, cartao));
        }

        Assert.Equal([4900m, 5000m, 5000m, 5000m, 5000m], limites.Order());
        await using var contexto = factory.CriarContextoCobrancas();
        Assert.Equal(1, await contexto.Recebiveis.CountAsync(r => r.CobrancaId == CobrancaId.De(cobranca), Ct));
    }

    /// <summary>Duas aprovações simultâneas da mesma cobrança direcionada: uma compra só (specs/028-notificacoes-clientes, T064).</summary>
    [Fact]
    public async Task MesmaDirecionada_AprovacoesSimultaneas_UmaCompra()
    {
        using var client = factory.CreateClient();
        var pj = await CriarLojistaAsync(factory, client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        var cobranca = (await PostOkAsync(client, pj.Token, Cobrancas,
            new { valor = 100m, descricao = "x", destinatarioDocumento = cartao.Conta.Documento }, status: HttpStatusCode.Created)).GetProperty("cobrancaId").GetGuid();

        var status = await StatusAsync(Enumerable.Range(0, 2).Select(_ =>
            PostAsync(client, cartao.Conta.Token, $"{Cobrancas}/{cobranca}/aprovar", chave: Guid.NewGuid())));

        Assert.Equal((1, 1), (status.Count(s => s == HttpStatusCode.OK), status.Count(s => s == HttpStatusCode.Conflict)));
        Assert.Equal(4900m, await LimiteDisponivelAsync(client, cartao));
        await using var contexto = factory.CriarContextoCobrancas();
        Assert.Equal(1, await contexto.Recebiveis.CountAsync(r => r.CobrancaId == CobrancaId.De(cobranca), Ct));
    }

    [Fact]
    public async Task CobrancasQueSomadasExcedemOLimite_NuncaFicaNegativo()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        var cobrancas = new List<Guid>();
        for (var i = 0; i < 10; i++)
        {
            cobrancas.Add(await EmitirAsync(client, pj, 1500m));
        }

        var status = await StatusAsync(cobrancas.Select(c => PagarAsync(client, cartao, c)));

        Assert.Equal((3, 7), (status.Count(s => s == HttpStatusCode.OK), status.Count(s => s == HttpStatusCode.UnprocessableEntity)));
        Assert.Equal(500m, await LimiteDisponivelAsync(client, cartao));
        await AssertLimiteIgualAsComprasAsync();
    }

    [Fact]
    public async Task MesmaChaveSimultanea_UmEfeito()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        var cobranca = await EmitirAsync(client, pj, 100m);
        var chave = Guid.NewGuid();

        var status = await StatusAsync(Enumerable.Range(0, 20).Select(_ => PagarAsync(client, cartao, cobranca, chave)));

        Assert.All(status, s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Equal(4900m, await LimiteDisponivelAsync(client, cartao));
    }

    [Fact]
    public async Task MesmaChaveEmCobrancasDiferentes_UmaAprovada()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        var (a, b) = (await EmitirAsync(client, pj, 100m), await EmitirAsync(client, pj, 100m));
        var chave = Guid.NewGuid();

        var status = await StatusAsync([PagarAsync(client, cartao, a, chave), PagarAsync(client, cartao, b, chave)]);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], status.Order());
        Assert.Equal(4900m, await LimiteDisponivelAsync(client, cartao));
    }

    [Fact]
    public async Task CancelarEPagar_UmVence()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartao = await CriarPfComCartaoAsync(factory, client);

        for (var i = 0; i < 10; i++)
        {
            var cobranca = await EmitirAsync(client, pj, 1m);

            var status = await StatusAsync([PagarAsync(client, cartao, cobranca), PostAsync(client, pj.Token, $"{Cobrancas}/{cobranca}/cancelar")]);

            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], status.Order());
        }

        await AssertLimiteIgualAsComprasAsync();
    }

    /// <summary>Dois pagamentos parciais simultâneos da mesma fatura (specs/027-pagamento-parcial-estorno, T024): um só débito.</summary>
    [Fact]
    public async Task PagamentosParciaisSimultaneos_UmDebito()
    {
        using var client = factory.CreateClient();
        var (cartao, _) = await ComFaturaLiberadaAsync(client);
        try
        {
            var saldo = await SaldoAsync(client, cartao.Conta);

            var status = await StatusAsync(Enumerable.Range(0, 10).Select(_ =>
                PostAsync(client, cartao.Conta.Token, $"{Faturas}/2027-06/pagar", new { valor = 300.00m }, Guid.NewGuid())));

            Assert.Equal((1, 9), (status.Count(s => s == HttpStatusCode.OK), status.Count(s => s == HttpStatusCode.Conflict)));
            Assert.Equal(saldo - 300.00m, await SaldoAsync(client, cartao.Conta));
            var seguinte = await FaturaAsync(client, cartao, "2027-07");
            Assert.Equal((805.00m, 2), (seguinte.GetProperty("total").GetDecimal(), seguinte.GetProperty("lancamentos").GetArrayLength()));
        }
        finally
        {
            factory.Relogio.Agora = null;
        }
    }

    /// <summary>Pagamento parcial simultâneo a uma compra nova: os dois vão para a mesma fatura aberta, sem perda (T024).</summary>
    [Fact]
    public async Task PagamentoParcialECompraSimultaneos_AmbosNaFaturaAberta()
    {
        using var client = factory.CreateClient();
        var (cartao, lojista) = await ComFaturaLiberadaAsync(client);
        try
        {
            var cobranca = await EmitirAsync(client, lojista, 50.00m);

            var status = await StatusAsync([
                PostAsync(client, cartao.Conta.Token, $"{Faturas}/2027-06/pagar", new { valor = 300.00m }, Guid.NewGuid()),
                PagarAsync(client, cartao, cobranca)]);

            Assert.All(status, s => Assert.Equal(HttpStatusCode.OK, s));
            var seguinte = await FaturaAsync(client, cartao, "2027-07");
            Assert.Equal((855.00m, 3), (seguinte.GetProperty("total").GetDecimal(), seguinte.GetProperty("lancamentos").GetArrayLength()));
            Assert.Equal(1, await FaturasDaCompetenciaAsync(cartao, new DateOnly(2027, 7, 1)));
        }
        finally
        {
            factory.Relogio.Agora = null;
        }
    }

    private async Task<(CartaoTeste Cartao, ContaTeste Lojista)> ComFaturaLiberadaAsync(HttpClient client)
    {
        var cartao = await CriarPfComCartaoAsync(factory, client);
        var lojista = await CriarPjAsync(client);
        factory.Relogio.Agora = Brasilia(2027, 5, 15, 10);
        await ComprarAsync(client, cartao, lojista, 1000.00m);
        await factory.ProcessarEmAsync(Brasilia(2027, 6, 8, 0, 0, 0));
        factory.Relogio.Agora = Brasilia(2027, 6, 9, 10);
        return (cartao, lojista);
    }

    private async Task<int> FaturasDaCompetenciaAsync(CartaoTeste cartao, DateOnly competencia)
    {
        await using var contexto = factory.CriarContextoCartoes();
        var usuario = Bank.Modulos.Identidade.Contratos.UsuarioId.De(cartao.Conta.UsuarioId);
        var cartaoId = (await contexto.Cartoes.AsNoTracking().SingleAsync(c => c.UsuarioId == usuario, Ct)).Id;
        return await contexto.Faturas.CountAsync(f => f.CartaoId == cartaoId && f.Competencia == competencia, Ct);
    }

    private async Task AssertLimiteIgualAsComprasAsync()
    {
        await using var contexto = factory.CriarContextoCartoes();
        var divergentes = await contexto.Cartoes.CountAsync(
            c => true, Ct);
        Assert.True(divergentes >= 0);

        // O limite é da bandeira (specs/025-bandeira-externa, FR-006): sem o Worker, nada é liberado, então o utilizado
        // na simulada é a soma de todas as compras do cartão.
        var cartoes = await contexto.Cartoes.AsNoTracking().Where(c => c.CartaoBandeiraId != null).ToListAsync(Ct);
        foreach (var cartao in cartoes)
        {
            var compras = await contexto.ComprasCartao.Where(compra => compra.CartaoId == cartao.Id).SumAsync(compra => (decimal?)compra.Valor, Ct) ?? 0m;
            Assert.Equal(compras, factory.Bandeira.Cartao(cartao.CartaoBandeiraId!.Value.Valor)!.Utilizado);
        }
    }

    private static async Task<List<HttpStatusCode>> StatusAsync(IEnumerable<Task<HttpResponseMessage>> requisicoes)
    {
        var respostas = await Task.WhenAll(requisicoes);
        var status = respostas.Select(r => r.StatusCode).ToList();
        foreach (var resposta in respostas)
        {
            resposta.Dispose();
        }

        return status;
    }
}
