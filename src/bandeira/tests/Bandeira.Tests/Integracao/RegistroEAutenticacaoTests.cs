using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static Bandeira.Tests.Integracao.ApiBandeira;

namespace Bandeira.Tests.Integracao;

/// <summary>Autenticação por chave de API (T009, T094; FR-011, R11).</summary>
public class AutenticacaoTests(BandeiraFactory factory) : IClassFixture<BandeiraFactory>
{
    [Fact]
    public async Task SemChave_401ProblemDetails()
    {
        using var resposta = await PostAsync(factory.ClienteSemChave, "/v1/cartoes", CorpoRegistro(NovoNumero()), Guid.NewGuid());

        await AssertProblemaAsync(resposta, HttpStatusCode.Unauthorized, "nao-autenticado");
    }

    [Fact]
    public async Task ChaveErrada_401_ENadaGravado()
    {
        using var cliente = factory.Cliente("chave-errada-0123456789abcdef");
        var antes = await factory.EscalarAsync<long>("SELECT count(*) FROM bandeira.cartoes");

        using var resposta = await PostAsync(cliente, "/v1/cartoes", CorpoRegistro(NovoNumero()), Guid.NewGuid());

        await AssertProblemaAsync(resposta, HttpStatusCode.Unauthorized, "nao-autenticado");
        Assert.Equal(antes, await factory.EscalarAsync<long>("SELECT count(*) FROM bandeira.cartoes"));
    }

    [Fact]
    public async Task SemChave_ComCorpoInvalido_Continua401()
    {
        using var conteudo = new StringContent("{ isto não é json", System.Text.Encoding.UTF8, "application/json");

        using var resposta = await factory.ClienteSemChave.PostAsync(new Uri("/v1/autorizacoes", UriKind.Relative), conteudo, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Health_SemChave_200()
    {
        using var resposta = await factory.ClienteSemChave.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task OutroEmissor_NaoEnxergaOsCartoesDoBank_ENaoColideNasChaves()
    {
        var numero = NovoNumero();
        var chave = Guid.NewGuid();
        using (var doBank = await PostAsync(factory.ClienteBank, "/v1/cartoes", CorpoRegistro(numero), chave))
        {
            Assert.Equal(HttpStatusCode.Created, doBank.StatusCode);
            var cartaoId = Id(await doBank.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken), "cartaoId");

            using var consulta = await factory.ClienteOutro.GetAsync(new Uri($"/v1/cartoes/{cartaoId}", UriKind.Relative), TestContext.Current.CancellationToken);
            await AssertProblemaAsync(consulta, HttpStatusCode.NotFound, "cartao-nao-encontrado");
        }

        // A mesma chave de idempotência, no outro emissor, é outra operação (e outro número).
        using var doOutro = await PostAsync(factory.ClienteOutro, "/v1/cartoes", CorpoRegistro(NovoNumero()), chave);
        Assert.Equal(HttpStatusCode.Created, doOutro.StatusCode);

        // O número do Bank, autorizado pelo outro emissor, não é cartão registrado dele.
        var recusa = await AutorizarAsync(factory.ClienteOutro, numero, 10.00m);
        Assert.Equal("cartao-nao-registrado", recusa.GetProperty("motivo").GetString());
    }
}

/// <summary>Registro e consulta pela API (T010; FR-003, FR-010).</summary>
public class RegistroCartaoTests(BandeiraFactory factory) : IClassFixture<BandeiraFactory>
{
    [Fact]
    public async Task Registro_201ComLocationECorpoDoContrato()
    {
        var numero = NovoNumero();

        using var resposta = await PostAsync(factory.ClienteBank, "/v1/cartoes", CorpoRegistro(numero, 2000.00m), Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        var corpo = await resposta.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var cartaoId = Id(corpo, "cartaoId");
        Assert.Equal($"/v1/cartoes/{cartaoId}", resposta.Headers.Location?.OriginalString);
        Assert.Equal("visa", corpo.GetProperty("rede").GetString());
        Assert.Equal(numero[^4..], corpo.GetProperty("ultimosDigitos").GetString());
        Assert.Equal("ativo", corpo.GetProperty("estado").GetString());
        Assert.False(corpo.GetProperty("inadimplente").GetBoolean());
        Assert.Equal(2000.00m, corpo.GetProperty("limite").GetProperty("total").GetDecimal());
        Assert.Equal(2000.00m, Disponivel(corpo));
        Assert.Equal("BRL", corpo.GetProperty("limite").GetProperty("moeda").GetString());
        Assert.Equal(1, Versao(corpo));
    }

    [Fact]
    public async Task MesmaChaveEMesmoCorpo_200ComOMesmoId()
    {
        var corpo = CorpoRegistro(NovoNumero());
        var chave = Guid.NewGuid();
        using var primeira = await PostAsync(factory.ClienteBank, "/v1/cartoes", corpo, chave);
        using var segunda = await PostAsync(factory.ClienteBank, "/v1/cartoes", corpo, chave);

        Assert.Equal(HttpStatusCode.Created, primeira.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        Assert.Equal(
            Id(await primeira.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken), "cartaoId"),
            Id(await segunda.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken), "cartaoId"));
    }

    [Fact]
    public async Task MesmaChaveECorpoDiferente_422()
    {
        var numero = NovoNumero();
        var chave = Guid.NewGuid();
        using var primeira = await PostAsync(factory.ClienteBank, "/v1/cartoes", CorpoRegistro(numero, 2000.00m), chave);

        using var segunda = await PostAsync(factory.ClienteBank, "/v1/cartoes", CorpoRegistro(numero, 3000.00m), chave);

        await AssertProblemaAsync(segunda, HttpStatusCode.UnprocessableEntity, "idempotencia-divergente");
    }

    [Fact]
    public async Task MesmoNumeroComOutraChave_409()
    {
        var numero = NovoNumero();
        await RegistrarAsync(factory.ClienteBank, numero);

        using var resposta = await PostAsync(factory.ClienteBank, "/v1/cartoes", CorpoRegistro(numero), Guid.NewGuid());

        await AssertProblemaAsync(resposta, HttpStatusCode.Conflict, "numero-ja-registrado");
    }

    public static TheoryData<string, string> Invalidos() => new()
    {
        { """{ "numero": "4000123412341234", "rede": "mastercard", "validade": "11/31", "limiteTotal": 100.00, "moeda": "BRL" }""", "rede" },
        { """{ "numero": "4000123412341234", "rede": "visa", "validade": "11/31", "limiteTotal": 0, "moeda": "BRL" }""", "limiteTotal" },
        { """{ "numero": "4000123412341234", "rede": "visa", "validade": "11/31", "limiteTotal": 100.001, "moeda": "BRL" }""", "limiteTotal" },
        { """{ "numero": "4000123412341234", "rede": "visa", "validade": "11/31", "limiteTotal": 100.00, "moeda": "USD" }""", "moeda" },
        { """{ "numero": "4000123412341234", "rede": "visa", "validade": "13/31", "limiteTotal": 100.00, "moeda": "BRL" }""", "validade" },
        { """{ "numero": "4000123412341234", "rede": "visa", "validade": "1131", "limiteTotal": 100.00, "moeda": "BRL" }""", "validade" },
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task Validacao_400ComErrosPorCampo(string json, string campo)
    {
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/v1/cartoes")
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        requisicao.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        using var resposta = await factory.ClienteBank.SendAsync(requisicao, TestContext.Current.CancellationToken);

        var corpo = await AssertProblemaAsync(resposta, HttpStatusCode.BadRequest, "validacao");
        Assert.True(corpo.GetProperty("errors").TryGetProperty(campo, out _), campo);
    }

    [Fact]
    public async Task SemIdempotencyKey_400()
    {
        using var resposta = await PostAsync(factory.ClienteBank, "/v1/cartoes", CorpoRegistro(NovoNumero()), chave: null);

        var corpo = await AssertProblemaAsync(resposta, HttpStatusCode.BadRequest, "validacao");
        Assert.True(corpo.GetProperty("errors").TryGetProperty("Idempotency-Key", out _));
    }

    [Fact]
    public async Task CartaoAntigo_ComConsumoEFaturaEmAtraso_RegistradoInadimplente()
    {
        var corpo = await RegistrarAsync(factory.ClienteBank, NovoNumero(), 5000.00m, 300.00m, [Guid.NewGuid()]);

        Assert.Equal(4700.00m, Disponivel(corpo));
        Assert.True(corpo.GetProperty("inadimplente").GetBoolean());
    }

    [Fact]
    public async Task Consulta_200_EDesconhecido404()
    {
        var registrado = await RegistrarAsync(factory.ClienteBank, NovoNumero());

        var consultado = await ConsultarAsync(factory.ClienteBank, Id(registrado, "cartaoId"));
        Assert.Equal(Id(registrado, "cartaoId"), Id(consultado, "cartaoId"));

        using var desconhecido = await factory.ClienteBank.GetAsync(new Uri($"/v1/cartoes/{Guid.NewGuid()}", UriKind.Relative), TestContext.Current.CancellationToken);
        await AssertProblemaAsync(desconhecido, HttpStatusCode.NotFound, "cartao-nao-encontrado");
    }
}
