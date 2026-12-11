using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static Bandeira.Tests.Integracao.ApiBandeira;

namespace Bandeira.Tests.Integracao;

/// <summary>Avisos de pagamento de fatura e inadimplência (T080; FR-008, FR-009, SC-004).</summary>
public class AvisosTests(BandeiraFactory factory) : IClassFixture<BandeiraFactory>
{
    private async Task<HttpResponseMessage> PagarAsync(Guid cartaoId, Guid faturaId, decimal valor, HttpClient? cliente = null) =>
        await PostAsync(cliente ?? factory.ClienteBank, $"/v1/cartoes/{cartaoId}/pagamentos-fatura", new { faturaId, valor, moeda = "BRL" }, faturaId);

    private async Task<HttpResponseMessage> InadimplenciaAsync(Guid cartaoId, Guid faturaId, HttpClient? cliente = null) =>
        await PostAsync(cliente ?? factory.ClienteBank, $"/v1/cartoes/{cartaoId}/inadimplencias", new { faturaId }, faturaId);

    private static async Task<JsonElement> OkAsync(HttpResponseMessage resposta)
    {
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return await resposta.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PagamentoDeFatura_LiberaUmaVez_MesmoRepetido()
    {
        var cartao = await RegistrarAsync(factory.ClienteBank, NovoNumero(), 2000.00m, 800.00m);
        var cartaoId = Id(cartao, "cartaoId");
        var faturaId = Guid.NewGuid();

        using var primeira = await PagarAsync(cartaoId, faturaId, 800.00m);
        var corpo = await OkAsync(primeira);
        Assert.False(corpo.GetProperty("repetido").GetBoolean());
        Assert.Equal(faturaId, Id(corpo, "faturaId"));
        Assert.Equal(2000.00m, Disponivel(corpo));

        for (var i = 0; i < 3; i++)
        {
            using var repetida = await PagarAsync(cartaoId, faturaId, 800.00m);
            Assert.True((await OkAsync(repetida)).GetProperty("repetido").GetBoolean());
        }

        Assert.Equal(2000.00m, Disponivel(await ConsultarAsync(factory.ClienteBank, cartaoId)));
    }

    /// <summary>Pagamento que só quitou juros (specs/027-pagamento-parcial-estorno, FR-007; T021).</summary>
    [Fact]
    public async Task PagamentoDeFatura_ValorZero_RetiraInadimplenciaSemLiberar()
    {
        var faturaId = Guid.NewGuid();
        var cartao = await RegistrarAsync(factory.ClienteBank, NovoNumero(), 2000.00m, 800.00m, [faturaId]);
        var cartaoId = Id(cartao, "cartaoId");

        using var resposta = await PagarAsync(cartaoId, faturaId, 0.00m);
        var corpo = await OkAsync(resposta);

        Assert.False(corpo.GetProperty("inadimplente").GetBoolean());
        Assert.Equal(1200.00m, Disponivel(corpo));
        Assert.Equal(1200.00m, Disponivel(await ConsultarAsync(factory.ClienteBank, cartaoId)));
        using var negativo = await PagarAsync(cartaoId, Guid.NewGuid(), -0.01m);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, negativo.StatusCode);
    }

    [Fact]
    public async Task ValorAcimaDoUtilizado_422SemGravar()
    {
        var cartao = await RegistrarAsync(factory.ClienteBank, NovoNumero(), 2000.00m, 100.00m);
        var cartaoId = Id(cartao, "cartaoId");

        using var resposta = await PagarAsync(cartaoId, Guid.NewGuid(), 100.01m);

        await AssertProblemaAsync(resposta, HttpStatusCode.UnprocessableEntity, "liberacao-acima-do-utilizado");
        Assert.Equal(0L, await factory.EscalarAsync<long>($"SELECT count(*) FROM bandeira.pagamentos_fatura WHERE cartao_id = '{cartaoId}'"));
        Assert.Equal(1900.00m, Disponivel(await ConsultarAsync(factory.ClienteBank, cartaoId)));
    }

    [Fact]
    public async Task Inadimplencia_RecusaCompras_ERepetidaNaoMudaNada_EOPagamentoVoltaAAutorizar()
    {
        var numero = NovoNumero();
        var cartao = await RegistrarAsync(factory.ClienteBank, numero, 2000.00m, 500.00m);
        var cartaoId = Id(cartao, "cartaoId");
        var faturaId = Guid.NewGuid();

        using (var marcada = await InadimplenciaAsync(cartaoId, faturaId))
        {
            var corpo = await OkAsync(marcada);
            Assert.Equal("marcada", corpo.GetProperty("efeito").GetString());
            Assert.True(corpo.GetProperty("inadimplente").GetBoolean());
        }

        using (var repetida = await InadimplenciaAsync(cartaoId, faturaId))
        {
            Assert.Equal("repetida", (await OkAsync(repetida)).GetProperty("efeito").GetString());
        }

        Assert.Equal("inadimplencia", (await AutorizarAsync(factory.ClienteBank, numero, 10.00m)).GetProperty("motivo").GetString());

        using (var paga = await PagarAsync(cartaoId, faturaId, 500.00m))
        {
            Assert.False((await OkAsync(paga)).GetProperty("inadimplente").GetBoolean());
        }

        Assert.Equal("aprovada", (await AutorizarAsync(factory.ClienteBank, numero, 10.00m)).GetProperty("resultado").GetString());
    }

    [Fact]
    public async Task Inadimplencia_DeFaturaJaPaga_Ignorada()
    {
        var cartao = await RegistrarAsync(factory.ClienteBank, NovoNumero(), 2000.00m, 500.00m);
        var cartaoId = Id(cartao, "cartaoId");
        var faturaId = Guid.NewGuid();
        using (var paga = await PagarAsync(cartaoId, faturaId, 500.00m))
        {
            await OkAsync(paga);
        }

        using var resposta = await InadimplenciaAsync(cartaoId, faturaId);

        var corpo = await OkAsync(resposta);
        Assert.Equal("ignorada-fatura-paga", corpo.GetProperty("efeito").GetString());
        Assert.False(corpo.GetProperty("inadimplente").GetBoolean());
    }

    [Fact]
    public async Task CartaoDesconhecidoOuDeOutroEmissor_404()
    {
        var cartao = await RegistrarAsync(factory.ClienteBank, NovoNumero(), 2000.00m, 500.00m);

        using (var desconhecido = await PagarAsync(Guid.NewGuid(), Guid.NewGuid(), 10.00m))
        {
            await AssertProblemaAsync(desconhecido, HttpStatusCode.NotFound, "cartao-nao-encontrado");
        }

        using var deOutro = await InadimplenciaAsync(Id(cartao, "cartaoId"), Guid.NewGuid(), factory.ClienteOutro);
        await AssertProblemaAsync(deOutro, HttpStatusCode.NotFound, "cartao-nao-encontrado");
    }

    [Fact]
    public async Task IdempotencyKeyDiferenteDaFatura_400()
    {
        var cartao = await RegistrarAsync(factory.ClienteBank, NovoNumero(), 2000.00m, 500.00m);

        using var resposta = await PostAsync(
            factory.ClienteBank, $"/v1/cartoes/{Id(cartao, "cartaoId")}/inadimplencias", new { faturaId = Guid.NewGuid() }, Guid.NewGuid());

        await AssertProblemaAsync(resposta, HttpStatusCode.BadRequest, "validacao");
    }
}
