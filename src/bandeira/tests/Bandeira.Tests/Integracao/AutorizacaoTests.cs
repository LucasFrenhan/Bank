using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bandeira.Api.Application.Autorizacoes;
using static Bandeira.Tests.Integracao.ApiBandeira;

namespace Bandeira.Tests.Integracao;

/// <summary>Autorização e confirmação pela API (T041; FR-004, FR-005, FR-023).</summary>
public class AutorizacaoTests(BandeiraFactory factory) : IClassFixture<BandeiraFactory>
{
    [Fact]
    public async Task Aprovacao_ComCodigoReservaCartaoELimite()
    {
        var numero = NovoNumero();
        var cartao = await RegistrarAsync(factory.ClienteBank, numero, 1000.00m);

        var aprovada = await AutorizarAsync(factory.ClienteBank, numero, 300.00m);

        Assert.Equal("aprovada", aprovada.GetProperty("resultado").GetString());
        Assert.Matches("^[A-Z0-9]{6}$", aprovada.GetProperty("codigoAutorizacao").GetString());
        Assert.True(aprovada.GetProperty("reservadaAte").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddMinutes(13));
        Assert.Equal(Id(cartao, "cartaoId"), Id(aprovada, "cartaoId"));
        Assert.Equal(700.00m, Disponivel(aprovada));
        Assert.Equal(2, Versao(aprovada));
        Assert.False(aprovada.TryGetProperty("motivo", out _));
    }

    [Fact]
    public async Task LimiteInsuficiente_RecusaComCartaoELimite()
    {
        var numero = NovoNumero();
        await RegistrarAsync(factory.ClienteBank, numero, 200.00m);

        var recusada = await AutorizarAsync(factory.ClienteBank, numero, 300.00m);

        Assert.Equal("recusada", recusada.GetProperty("resultado").GetString());
        Assert.Equal("limite-insuficiente", recusada.GetProperty("motivo").GetString());
        Assert.Equal(200.00m, Disponivel(recusada));
        Assert.False(recusada.TryGetProperty("codigoAutorizacao", out _));
    }

    [Fact]
    public async Task Inadimplencia_Recusa()
    {
        var numero = NovoNumero();
        await RegistrarAsync(factory.ClienteBank, numero, 1000.00m, 100.00m, [Guid.NewGuid()]);

        var recusada = await AutorizarAsync(factory.ClienteBank, numero, 10.00m);

        Assert.Equal("inadimplencia", recusada.GetProperty("motivo").GetString());
    }

    [Fact]
    public async Task CartaoBloqueado_Recusa()
    {
        var numero = NovoNumero();
        var cartao = await RegistrarAsync(factory.ClienteBank, numero, 1000.00m);
        await factory.EscalarAsync<object>($"UPDATE bandeira.cartoes SET estado = 'Bloqueado' WHERE id = '{Id(cartao, "cartaoId")}'");

        var recusada = await AutorizarAsync(factory.ClienteBank, numero, 10.00m);

        Assert.Equal("cartao-bloqueado", recusada.GetProperty("motivo").GetString());
        Assert.Equal(Id(cartao, "cartaoId"), Id(recusada, "cartaoId"));
    }

    [Fact]
    public async Task NaoRegistrado_ValidadeDiferente_SemCartaoNemLimite()
    {
        var numero = NovoNumero();
        await RegistrarAsync(factory.ClienteBank, numero);

        foreach (var recusada in new[]
        {
            await AutorizarAsync(factory.ClienteBank, NovoNumero(), 10.00m),
            await AutorizarAsync(factory.ClienteBank, numero, 10.00m, validade: "12/31"),
        })
        {
            Assert.Equal("cartao-nao-registrado", recusada.GetProperty("motivo").GetString());
            Assert.False(recusada.TryGetProperty("cartaoId", out _));
            Assert.False(recusada.TryGetProperty("limite", out _));
        }
    }

    [Fact]
    public async Task MesmaChave_MesmaResposta_ELimiteConsumidoUmaVez_ECorpoDiferente422()
    {
        var numero = NovoNumero();
        var cartao = await RegistrarAsync(factory.ClienteBank, numero, 1000.00m);
        var chave = Guid.NewGuid();

        var primeira = await AutorizarAsync(factory.ClienteBank, numero, 300.00m, chave);
        var segunda = await AutorizarAsync(factory.ClienteBank, numero, 300.00m, chave);

        Assert.Equal(Id(primeira, "autorizacaoId"), Id(segunda, "autorizacaoId"));
        Assert.Equal(primeira.GetProperty("codigoAutorizacao").GetString(), segunda.GetProperty("codigoAutorizacao").GetString());
        Assert.Equal(700.00m, Disponivel(await ConsultarAsync(factory.ClienteBank, Id(cartao, "cartaoId"))));

        using var divergente = await PostAsync(factory.ClienteBank, "/v1/autorizacoes", CorpoAutorizacao(numero, 301.00m), chave);
        await AssertProblemaAsync(divergente, HttpStatusCode.UnprocessableEntity, "idempotencia-divergente");
    }

    public static TheoryData<object, string> Invalidos() => new()
    {
        { CorpoAutorizacao("4000123412341234", 0.00m), "valor" },
        { CorpoAutorizacao("4000123412341234", 1.001m), "valor" },
        { new { numero = "4000123412341234", validade = "11/31", valor = 1.00m, moeda = "USD", estabelecimento = "Loja", parcelas = 1 }, "moeda" },
        { CorpoAutorizacao("4000123412341234", 1.00m, parcelas: 0), "parcelas" },
        { CorpoAutorizacao("40001234", 1.00m), "numero" },
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task Validacao_400(object corpo, string campo)
    {
        using var resposta = await PostAsync(factory.ClienteBank, "/v1/autorizacoes", corpo, Guid.NewGuid());

        var problema = await AssertProblemaAsync(resposta, HttpStatusCode.BadRequest, "validacao");
        Assert.True(problema.GetProperty("errors").TryGetProperty(campo, out _), campo);
    }

    [Fact]
    public async Task Confirmacao_200_Desconhecida404_Recusada422()
    {
        var numero = NovoNumero();
        await RegistrarAsync(factory.ClienteBank, numero, 100.00m);
        var aprovada = await AutorizarAsync(factory.ClienteBank, numero, 100.00m);
        var recusada = await AutorizarAsync(factory.ClienteBank, numero, 100.00m);

        using (var confirmada = await PostAsync(factory.ClienteBank, $"/v1/autorizacoes/{Id(aprovada, "autorizacaoId")}/confirmacao", null))
        {
            Assert.Equal(HttpStatusCode.OK, confirmada.StatusCode);
            var corpo = await confirmada.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
            Assert.Equal("confirmada", corpo.GetProperty("estado").GetString());
            Assert.False(corpo.GetProperty("tardia").GetBoolean());
            Assert.Equal(0.00m, Disponivel(corpo));
        }

        using (var desconhecida = await PostAsync(factory.ClienteBank, $"/v1/autorizacoes/{Guid.NewGuid()}/confirmacao", null))
        {
            await AssertProblemaAsync(desconhecida, HttpStatusCode.NotFound, "autorizacao-nao-encontrada");
        }

        using var deRecusada = await PostAsync(factory.ClienteBank, $"/v1/autorizacoes/{Id(recusada, "autorizacaoId")}/confirmacao", null);
        await AssertProblemaAsync(deRecusada, HttpStatusCode.UnprocessableEntity, "autorizacao-recusada");
    }
}

/// <summary>Concorrência no limite (T042; FR-006): o bloqueio do cartão serializa as decisões.</summary>
public class ConcorrenciaAutorizacaoTests(BandeiraFactory factory) : IClassFixture<BandeiraFactory>
{
    [Fact]
    public async Task DezAutorizacoesParalelas_SomaAprovadaNuncaPassaDoDisponivel()
    {
        var numero = NovoNumero();
        var cartao = await RegistrarAsync(factory.ClienteBank, numero, 1000.00m);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => AutorizarAsync(factory.ClienteBank, numero, 150.00m)));

        var aprovadas = respostas.Count(r => r.GetProperty("resultado").GetString() == "aprovada");
        Assert.Equal(6, aprovadas);
        Assert.All(respostas.Where(r => r.GetProperty("resultado").GetString() == "recusada"),
            r => Assert.Equal("limite-insuficiente", r.GetProperty("motivo").GetString()));
        var utilizado = await factory.EscalarAsync<decimal>($"SELECT limite_utilizado FROM bandeira.cartoes WHERE id = '{Id(cartao, "cartaoId")}'");
        Assert.Equal(aprovadas * 150.00m, utilizado);
    }
}

/// <summary>Expiração das reservas pela rotina (T062; FR-007, SC-006).</summary>
public class ExpiracaoReservaTests(BandeiraFactory factory) : IClassFixture<BandeiraFactory>, IDisposable
{
    public void Dispose()
    {
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    private Task<int> ExpirarAsync() => factory.NoEscopoAsync<ExpirarReservas, int>(e => e.ExecutarAsync(100, CancellationToken.None));

    [Fact]
    public async Task ReservaNaoConfirmada_DesfeitaDepoisDe14Min_EConfirmacaoTardiaConsomeDeNovo()
    {
        var numero = NovoNumero();
        var cartao = await RegistrarAsync(factory.ClienteBank, numero, 1000.00m);
        var cartaoId = Id(cartao, "cartaoId");
        var aprovada = await AutorizarAsync(factory.ClienteBank, numero, 300.00m);

        factory.Relogio.Avancar(TimeSpan.FromMinutes(13));
        await ExpirarAsync();
        Assert.Equal(700.00m, Disponivel(await ConsultarAsync(factory.ClienteBank, cartaoId)));

        factory.Relogio.Avancar(TimeSpan.FromMinutes(2));
        Assert.True(await ExpirarAsync() >= 1);
        var depois = await ConsultarAsync(factory.ClienteBank, cartaoId);
        Assert.Equal(1000.00m, Disponivel(depois));
        Assert.Equal(3, Versao(depois));

        // Consome todo o limite e confirma a reserva desfeita: tardia, disponível negativo.
        await AutorizarAsync(factory.ClienteBank, numero, 1000.00m);
        using var tardia = await PostAsync(factory.ClienteBank, $"/v1/autorizacoes/{Id(aprovada, "autorizacaoId")}/confirmacao", null);
        Assert.Equal(HttpStatusCode.OK, tardia.StatusCode);
        var corpo = await tardia.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.True(corpo.GetProperty("tardia").GetBoolean());
        Assert.Equal(-300.00m, Disponivel(corpo));
    }

    [Fact]
    public async Task ReservaConfirmada_NaoEhDesfeita()
    {
        var numero = NovoNumero();
        var cartao = await RegistrarAsync(factory.ClienteBank, numero, 1000.00m);
        var aprovada = await AutorizarAsync(factory.ClienteBank, numero, 300.00m);
        using (var confirmada = await PostAsync(factory.ClienteBank, $"/v1/autorizacoes/{Id(aprovada, "autorizacaoId")}/confirmacao", null))
        {
            Assert.Equal(HttpStatusCode.OK, confirmada.StatusCode);
        }

        factory.Relogio.Avancar(TimeSpan.FromMinutes(20));
        await ExpirarAsync();

        Assert.Equal(700.00m, Disponivel(await ConsultarAsync(factory.ClienteBank, Id(cartao, "cartaoId"))));
    }
}
