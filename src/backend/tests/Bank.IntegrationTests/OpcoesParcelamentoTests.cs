using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// <c>GET /api/v1/cartoes/meu/opcoes-parcelamento</c> (specs/026-parcelamento-compras, US2; FR-007, FR-007a; SC-003;
/// T045). 401 e 403 estão em <see cref="SegurancaCartoesTests"/>.
/// </summary>
public class OpcoesParcelamentoTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task MilComDisponivelDeMilECem_FormatoEMarca()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1100m);

        var json = await GetOkAsync(client, cartao.Conta.Token, Rota("1000.00"));

        Assert.Equal(["valor", "moeda", "limiteDisponivel", "opcoes"], json.EnumerateObject().Select(p => p.Name));
        Assert.Equal((1000.00m, "BRL", 1100m), (json.GetProperty("valor").GetDecimal(), json.GetProperty("moeda").GetString(), json.GetProperty("limiteDisponivel").GetDecimal()));
        var opcoes = json.GetProperty("opcoes").EnumerateArray().ToList();
        Assert.Equal(Enumerable.Range(1, 24), opcoes.Select(o => o.GetProperty("parcelas").GetInt32()));
        Assert.Equal(
            ["parcelas", "valorPrimeiraParcela", "valorDemaisParcelas", "jurosPercentual", "total", "acimaDoLimiteDisponivel"],
            opcoes[0].EnumerateObject().Select(p => p.Name));
        var dezoito = opcoes[17];
        Assert.Equal((62.26m, 62.22m, 12m, 1120.00m, true),
            (dezoito.GetProperty("valorPrimeiraParcela").GetDecimal(), dezoito.GetProperty("valorDemaisParcelas").GetDecimal(),
             dezoito.GetProperty("jurosPercentual").GetDecimal(), dezoito.GetProperty("total").GetDecimal(), dezoito.GetProperty("acimaDoLimiteDisponivel").GetBoolean()));
        Assert.All(opcoes.Take(17), o => Assert.False(o.GetProperty("acimaDoLimiteDisponivel").GetBoolean()));
        Assert.All(opcoes.Skip(17), o => Assert.True(o.GetProperty("acimaDoLimiteDisponivel").GetBoolean()));
    }

    [Theory]
    [InlineData("59.99", 1)]
    [InlineData("360.00", 12)]
    [InlineData("10000.00", 24)]
    public async Task QuantidadeDeOpcoes_PeloValor(string valor, int maximo)
    {
        using var client = factory.CreateClient();
        var cartao = await CriarPfComCartaoAsync(factory, client);

        var json = await GetOkAsync(client, cartao.Conta.Token, Rota(valor));

        Assert.Equal(maximo, json.GetProperty("opcoes").GetArrayLength());
    }

    [Theory]
    [InlineData("")]
    [InlineData("?valor=0")]
    [InlineData("?valor=-5")]
    [InlineData("?valor=10.001")]
    public async Task ValorInvalido_400NoCampoValor(string consulta)
    {
        using var client = factory.CreateClient();
        var cartao = await CriarPfComCartaoAsync(factory, client);

        using var resposta = await client.SendAsync(Requisicao(cartao.Conta.Token, MeuCartao + "/opcoes-parcelamento" + consulta), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct)).RootElement;
        Assert.Equal(Tipo("validacao"), json.GetProperty("type").GetString());
        Assert.True(json.GetProperty("errors").TryGetProperty("valor", out _));
    }

    [Fact]
    public async Task SemCartao_404()
    {
        using var client = factory.CreateClient();
        var pf = await NoHorarioRealAsync(factory, () => CriarPfAsync(client));

        using var resposta = await client.SendAsync(Requisicao(pf.Token, Rota("10.00")), Ct);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
        Assert.Equal(Tipo("cartao-nao-encontrado"), JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("type").GetString());
    }

    /// <summary>SC-003: a opção mostrada é exatamente o que o pagamento lança.</summary>
    [Fact]
    public async Task OpcaoEscolhida_LancaOsValoresMostrados()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 5000m);
        var lojista = await CriarLojistaAsync(factory, client);
        factory.Relogio.Agora = Brasilia(2027, 9, 20);
        var cobranca = await EmitirAsync(client, lojista, 1000.00m);
        var opcao = (await GetOkAsync(client, cartao.Conta.Token, Rota("1000.00"))).GetProperty("opcoes")[13]; // 14x

        using var resposta = await PagarAsync(client, cartao, cobranca, corpo: new
        {
            nomeTitularCartao = "LUCAS SILVA", numeroCartao = cartao.Numero, validade = cartao.Validade, cvv = cartao.Cvv, parcelas = 14,
        });

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        await using var cartoes = factory.CriarContextoCartoes();
        var referencia = Bank.Modulos.Cartoes.Contratos.ReferenciaCobranca.De(cobranca);
        var compra = await cartoes.ComprasCartao.AsNoTracking().SingleAsync(c => c.CobrancaId == referencia, Ct);
        var valores = await cartoes.LancamentosFatura.AsNoTracking().Where(l => l.CompraId == compra.Id).OrderBy(l => l.NumeroParcela).Select(l => l.Valor).ToListAsync(Ct);
        Assert.Equal(opcao.GetProperty("total").GetDecimal(), compra.Total);
        Assert.Equal(opcao.GetProperty("valorPrimeiraParcela").GetDecimal(), valores[0]);
        Assert.All(valores.Skip(1), v => Assert.Equal(opcao.GetProperty("valorDemaisParcelas").GetDecimal(), v));
        Assert.Equal(14, valores.Count);
    }

    private static string Rota(string valor) => $"{MeuCartao}/opcoes-parcelamento?valor={valor}";

    private static HttpRequestMessage Requisicao(string token, string rota)
    {
        var requisicao = new HttpRequestMessage(HttpMethod.Get, rota);
        requisicao.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return requisicao;
    }
}
