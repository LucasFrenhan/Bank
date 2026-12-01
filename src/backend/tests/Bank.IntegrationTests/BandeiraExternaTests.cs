using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Bank.IntegrationTests.Simulacao;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>Ajudantes dos testes da bandeira externa (specs/025-bandeira-externa).</summary>
internal static class ApiBandeiraExterna
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>PF com cartão do limite escolhido, registrado (ou não) na simulada.</summary>
    public static async Task<CartaoTeste> CriarPfComCartaoAsync(CartoesApiFactory factory, HttpClient client, decimal limite, string bandeira = "001")
    {
        var conta = await NoHorarioRealAsync(factory, () => CriarPfAsync(client));
        await PostOkAsync(client, conta.Token, Cartoes, new { bandeira, limite }, status: HttpStatusCode.Created);
        var dados = await GetOkAsync(client, conta.Token, MeusDados);
        return new CartaoTeste(conta, dados.GetProperty("numero").GetString()!, dados.GetProperty("validade").GetString()!, dados.GetProperty("cvv").GetString()!);
    }

    public static async Task<JsonElement> ProblemaAsync(HttpResponseMessage resposta, HttpStatusCode status, string codigo)
    {
        Assert.Equal(status, resposta.StatusCode);
        var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct)).RootElement;
        Assert.Equal(Tipo(codigo), corpo.GetProperty("type").GetString());
        return corpo;
    }

    public static int Autorizacoes(BandeiraSimulada bandeira) => bandeira.Contar("/v1/autorizacoes", HttpMethod.Post) - bandeira.Contar("/confirmacao");
}

/// <summary>Compra autorizada pela bandeira (specs/025-bandeira-externa, US1, cenários 1 a 5; T049).</summary>
public class AutorizacaoBandeiraTests(SemCircuitoApiFactory factory) : IClassFixture<SemCircuitoApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Cenario1_Aprovada_ComOCodigoDaBandeira_ECopiaDoLimite()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var lojista = await CriarLojistaAsync(factory, client);
        var cobranca = await EmitirAsync(client, lojista, 300m);

        using var resposta = await PagarAsync(client, cartao, cobranca);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(Ct)).RootElement;
        Assert.StartsWith("S", corpo.GetProperty("codigoAutorizacao").GetString(), StringComparison.Ordinal);
        Assert.Equal(700m, await LimiteDisponivelAsync(client, cartao));
        Assert.Equal(300m, factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Utilizado);
    }

    [Fact]
    public async Task Cenario2_LimiteInsuficiente_422_ECobrancaPendenteComARecusa()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 200m);
        var lojista = await CriarLojistaAsync(factory, client);
        var cobranca = await EmitirAsync(client, lojista, 300m);

        using var resposta = await PagarAsync(client, cartao, cobranca);

        await ApiBandeiraExterna.ProblemaAsync(resposta, HttpStatusCode.UnprocessableEntity, "limite-cartao-insuficiente");
        var detalhe = await GetOkAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}");
        Assert.Equal("Pendente", detalhe.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Cenario3_DadosDeOutroCartao_422_ESemChamarABandeira()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var outro = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var lojista = await CriarLojistaAsync(factory, client);
        var cobranca = await EmitirAsync(client, lojista, 10m);
        var antes = ApiBandeiraExterna.Autorizacoes(factory.Bandeira);

        using var resposta = await PagarAsync(client, cartao, cobranca, corpo: outro.Corpo());

        await ApiBandeiraExterna.ProblemaAsync(resposta, HttpStatusCode.UnprocessableEntity, "cartao-nao-autorizado");
        Assert.Equal(antes, ApiBandeiraExterna.Autorizacoes(factory.Bandeira));
    }

    [Fact]
    public async Task Cenario4_MesmaChave_MesmoComprovante_EUmaSoReserva()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var lojista = await CriarLojistaAsync(factory, client);
        var cobranca = await EmitirAsync(client, lojista, 100m);
        var chave = Guid.NewGuid();

        using var primeira = await PagarAsync(client, cartao, cobranca, chave);
        using var segunda = await PagarAsync(client, cartao, cobranca, chave);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (primeira.StatusCode, segunda.StatusCode));
        Assert.Equal(await primeira.Content.ReadAsStringAsync(Ct), await segunda.Content.ReadAsStringAsync(Ct));
        Assert.Equal(100m, factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Utilizado);
    }

    [Fact]
    public async Task Cenario5_CartaoPendente_422_ESemChamarABandeira()
    {
        using var client = factory.CreateClient();
        factory.Bandeira.ForaDoAr = true;
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        factory.Bandeira.Normalizar();
        var lojista = await CriarLojistaAsync(factory, client);
        var cobranca = await EmitirAsync(client, lojista, 10m);
        var antes = ApiBandeiraExterna.Autorizacoes(factory.Bandeira);

        using var resposta = await PagarAsync(client, cartao, cobranca);

        await ApiBandeiraExterna.ProblemaAsync(resposta, HttpStatusCode.UnprocessableEntity, "cartao-pendente-registro");
        Assert.Equal(antes, ApiBandeiraExterna.Autorizacoes(factory.Bandeira));
        Assert.Equal("pendente-registro", (await GetOkAsync(client, cartao.Conta.Token, MeuCartao)).GetProperty("estado").GetString());
    }
}

/// <summary>Fábrica sem circuito na prática (mínimo de chamadas alto): os testes que derrubam a simulada não se afetam.</summary>
public sealed class SemCircuitoApiFactory : CartoesApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Cartoes:Bandeira:CircuitoMinimoChamadas", "100000");
    }
}

/// <summary>Fábrica com o circuito curto (pausa de 1 s) para a US2.</summary>
public sealed class BandeiraIndisponivelApiFactory : CartoesApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Cartoes:Bandeira:CircuitoPausa", "00:00:01");
    }
}

/// <summary>Bandeira fora do ar não aprova compras (specs/025-bandeira-externa, US2; T065).</summary>
public class BandeiraIndisponivelTests(BandeiraIndisponivelApiFactory factory) : IClassFixture<BandeiraIndisponivelApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    /// <summary>Simulada normal e circuito fechado de novo (pausa de 1 s + chamada de teste bem-sucedida).</summary>
    private async Task<(HttpClient Client, CartaoTeste Cartao, ContaTeste Lojista)> PrepararAsync()
    {
        factory.Bandeira.Normalizar();
        await Task.Delay(TimeSpan.FromSeconds(1.2), Ct);
        var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        Assert.Equal("ativo", (await GetOkAsync(client, cartao.Conta.Token, MeuCartao)).GetProperty("estado").GetString());
        return (client, cartao, await CriarLojistaAsync(factory, client));
    }

    [Fact]
    public async Task ForaDoAr_503ComRetryAfter_RecusaRegistrada_ENadaNaFatura()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        var cobranca = await EmitirAsync(client, lojista, 10m);
        factory.Bandeira.ForaDoAr = true;

        using var resposta = await PagarAsync(client, cartao, cobranca);

        await ApiBandeiraExterna.ProblemaAsync(resposta, HttpStatusCode.ServiceUnavailable, "servico-pagamento-indisponivel");
        Assert.Equal("5", resposta.Headers.RetryAfter?.Delta?.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("Pendente", (await GetOkAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}")).GetProperty("status").GetString());
        Assert.Equal(1000m, await LimiteDisponivelAsync(client, cartao));
    }

    [Fact]
    public async Task Lenta_RespondeEmAte5Segundos()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        var cobranca = await EmitirAsync(client, lojista, 10m);
        factory.Bandeira.Atraso = TimeSpan.FromSeconds(20);

        var cronometro = Stopwatch.StartNew();
        using var resposta = await PagarAsync(client, cartao, cobranca);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        Assert.True(cronometro.Elapsed < TimeSpan.FromSeconds(5.5), $"Demorou {cronometro.Elapsed}.");
    }

    [Fact]
    public async Task CircuitoAberto_RespondeEmMenosDe1s_SemChamarABandeira_EVoltaSozinho()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        factory.Bandeira.StatusForcado = HttpStatusCode.InternalServerError;
        for (var i = 0; i < 6; i++)
        {
            using var falha = await PagarAsync(client, cartao, await EmitirAsync(client, lojista, 1m));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, falha.StatusCode);
        }

        var recebidas = factory.Bandeira.Recebidas.Count;
        var cobranca = await EmitirAsync(client, lojista, 1m);
        var cronometro = Stopwatch.StartNew();
        using (var aberto = await PagarAsync(client, cartao, cobranca))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, aberto.StatusCode);
        }

        Assert.True(cronometro.Elapsed < TimeSpan.FromSeconds(1), $"Demorou {cronometro.Elapsed}.");
        Assert.Equal(recebidas, factory.Bandeira.Recebidas.Count);

        factory.Bandeira.Normalizar();
        await Task.Delay(TimeSpan.FromSeconds(1.2), Ct);
        using var depois = await PagarAsync(client, cartao, cobranca);
        Assert.Equal(HttpStatusCode.OK, depois.StatusCode);
    }

    public static TheoryData<string> Falhas() => ["500", "401", "json"];

    [Theory]
    [MemberData(nameof(Falhas))]
    public async Task RespostaInvalida_503_NuncaAprovacao(string falha)
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        var cobranca = await EmitirAsync(client, lojista, 10m);
        if (falha == "json")
        {
            factory.Bandeira.JsonInvalido = true;
        }
        else
        {
            factory.Bandeira.StatusForcado = (HttpStatusCode)int.Parse(falha, System.Globalization.CultureInfo.InvariantCulture);
        }

        using var resposta = await PagarAsync(client, cartao, cobranca);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
    }

    [Fact]
    public async Task MesmaChaveDepoisDo503_ComABandeiraDeVolta_Aprova()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        var cobranca = await EmitirAsync(client, lojista, 10m);
        var chave = Guid.NewGuid();
        factory.Bandeira.ForaDoAr = true;
        using (var indisponivel = await PagarAsync(client, cartao, cobranca, chave))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, indisponivel.StatusCode);
        }

        factory.Bandeira.Normalizar();
        using var aprovada = await PagarAsync(client, cartao, cobranca, chave);

        Assert.Equal(HttpStatusCode.OK, aprovada.StatusCode);
    }

    [Fact]
    public async Task AprovacaoDepoisDoTempoLimite_RecusaNoBank_ESemEventoDeCompra()
    {
        var (client, cartao, lojista) = await PrepararAsync();
        using var _ = client;
        var cobranca = await EmitirAsync(client, lojista, 10m);
        factory.Bandeira.AprovarDepoisDoTempo = TimeSpan.FromSeconds(20);

        using var resposta = await PagarAsync(client, cartao, cobranca);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        await using var cartoes = factory.CriarContextoCartoes();
        var cartaoId = (await cartoes.Cartoes.AsNoTracking().SingleAsync(c => c.UsuarioId == Bank.Modulos.Identidade.Contratos.UsuarioId.De(cartao.Conta.UsuarioId), Ct)).Id.Valor.ToString();
        await using var contexto = factory.CriarContexto();
        var eventos = await contexto.EventosOutbox.AsNoTracking().Where(e => e.Tipo == "cartoes.compra-registrada").ToListAsync(Ct);
        Assert.DoesNotContain(eventos, e => e.Payload.Contains(cartaoId, StringComparison.Ordinal));
    }
}

/// <summary>Com a bandeira fora do ar, o resto do banco funciona (specs/025-bandeira-externa, FR-028, SC-003; T066).</summary>
public class BandeiraForaDoArIsolamentoTests(SemCircuitoApiFactory factory) : IClassFixture<SemCircuitoApiFactory>, IDisposable
{
    public void Dispose()
    {
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task TransferenciaExtratoCartaoEFaturas_FuncionamSemABandeira()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var outra = await NoHorarioRealAsync(factory, () => CriarPfAsync(client));
        factory.Bandeira.ForaDoAr = true;

        using (var transferencia = await TransferirAsync(client, cartao.Conta, outra.Documento, 10m))
        {
            Assert.Equal(HttpStatusCode.Created, transferencia.StatusCode);
        }

        Assert.Equal(1000m, await LimiteDisponivelAsync(client, cartao));
        await GetOkAsync(client, cartao.Conta.Token, Faturas);
        Assert.Equal(0, factory.Bandeira.Contar("/v1/cartoes/") - factory.Bandeira.Contar("/v1/cartoes/", HttpMethod.Post));
    }
}

/// <summary>Registro do cartão com o limite escolhido (specs/025-bandeira-externa, US3; T072).</summary>
public class RegistroBandeiraTests(SemCircuitoApiFactory factory) : IClassFixture<SemCircuitoApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Cenario1_Ativo_ComOLimiteEscolhido_NaBandeiraTambem()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 2000m);

        var meu = await GetOkAsync(client, cartao.Conta.Token, MeuCartao);

        Assert.Equal(("ativo", 2000m, 2000m), (meu.GetProperty("estado").GetString(), meu.GetProperty("limiteTotal").GetDecimal(), meu.GetProperty("limiteDisponivel").GetDecimal()));
        Assert.Equal(2000m, factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Total);
    }

    [Fact]
    public async Task Cenario2_BandeiraForaDoAr_201Pendente()
    {
        using var client = factory.CreateClient();
        var conta = await NoHorarioRealAsync(factory, () => CriarPfAsync(client));
        factory.Bandeira.ForaDoAr = true;

        var criado = await PostOkAsync(client, conta.Token, Cartoes, new { bandeira = "001", limite = 1500m }, status: HttpStatusCode.Created);

        Assert.Equal("pendente-registro", criado.GetProperty("estado").GetString());
    }

    public static TheoryData<decimal> LimitesInvalidos() => [50.00m, 10000.00m, 100.001m];

    [Theory]
    [MemberData(nameof(LimitesInvalidos))]
    public async Task Cenario4_LimiteForaDaFaixa_400NoCampoLimite(decimal limite)
    {
        using var client = factory.CreateClient();
        var conta = await NoHorarioRealAsync(factory, () => CriarPfAsync(client));

        using var resposta = await PostAsync(client, conta.Token, Cartoes, new { bandeira = "001", limite });

        var corpo = await ApiBandeiraExterna.ProblemaAsync(resposta, HttpStatusCode.BadRequest, "validacao");
        Assert.True(corpo.GetProperty("errors").TryGetProperty("limite", out _));
    }

    [Fact]
    public async Task Cenario5_RespostaPerdida_ANovaTentativaRecebeOMesmoId()
    {
        using var client = factory.CreateClient();
        var conta = await NoHorarioRealAsync(factory, () => CriarPfAsync(client));
        factory.Bandeira.PerderRespostaDoRegistro = true;
        await PostOkAsync(client, conta.Token, Cartoes, new { bandeira = "001", limite = 1000m }, status: HttpStatusCode.Created);
        factory.Bandeira.Normalizar();
        var naBandeira = factory.Bandeira.CartaoPorNumero((await GetOkAsync(client, conta.Token, MeusDados)).GetProperty("numero").GetString()!)!;

        await using var escopo = factory.Services.CreateAsyncScope();
        await using var contexto = factory.CriarContextoCartoes();
        var pendente = await contexto.Cartoes.AsNoTracking().SingleAsync(c => c.UsuarioId == Bank.Modulos.Identidade.Contratos.UsuarioId.De(conta.UsuarioId), Ct);
        var (_, resultado) = await escopo.ServiceProvider.GetRequiredService<RegistroNaBandeira>().RegistrarAsync(pendente, Ct);

        Assert.Equal(ResultadoRegistro.Ativado, resultado);
        await using var depois = factory.CriarContextoCartoes();
        Assert.Equal(naBandeira.Id, (await depois.Cartoes.AsNoTracking().SingleAsync(c => c.Id == pendente.Id, Ct)).CartaoBandeiraId!.Value.Valor);
    }

    [Fact]
    public async Task Mastercard_RegistradoComARedeMastercard()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m, bandeira: "002");

        var corpo = factory.Bandeira.Recebidas.Last(r => r.Rota == "/v1/cartoes" && r.Corpo!.Contains(cartao.Numero, StringComparison.Ordinal)).Corpo!;

        Assert.Contains("\"rede\":\"mastercard\"", corpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cenario6_CartaoAntigo_RegistradoComOConsumo()
    {
        using var client = factory.CreateClient();
        var conta = await NoHorarioRealAsync(factory, () => CriarPfAsync(client));
        factory.Bandeira.ForaDoAr = true;
        await PostOkAsync(client, conta.Token, Cartoes, new { bandeira = "001", limite = 5000m }, status: HttpStatusCode.Created);
        factory.Bandeira.Normalizar();
        await using (var contexto = factory.CriarContextoCartoes())
        {
            await contexto.Database.ExecuteSqlRawAsync(
                "INSERT INTO cartoes.registro_inicial_bandeira (cartao_id, limite_utilizado) SELECT id, 300 FROM cartoes.cartoes WHERE usuario_id = {0}",
                [conta.UsuarioId], Ct);
        }

        await using var escopo = factory.Services.CreateAsyncScope();
        await using var leitura = factory.CriarContextoCartoes();
        var pendente = await leitura.Cartoes.AsNoTracking().SingleAsync(c => c.UsuarioId == Bank.Modulos.Identidade.Contratos.UsuarioId.De(conta.UsuarioId), Ct);
        await escopo.ServiceProvider.GetRequiredService<RegistroNaBandeira>().RegistrarAsync(pendente, Ct);

        var numero = (await GetOkAsync(client, conta.Token, MeusDados)).GetProperty("numero").GetString()!;
        Assert.Equal(300m, factory.Bandeira.CartaoPorNumero(numero)!.Utilizado);
        Assert.Equal(4700m, (await GetOkAsync(client, conta.Token, MeuCartao)).GetProperty("limiteDisponivel").GetDecimal());
        await using var depois = factory.CriarContextoCartoes();
        Assert.False(await depois.RegistrosIniciaisBandeira.AnyAsync(r => r.CartaoId == pendente.Id, Ct));
    }

    [Fact]
    public async Task Limites_FaixaEPadrao()
    {
        using var client = factory.CreateClient();
        var conta = await NoHorarioRealAsync(factory, () => CriarPfAsync(client));

        var limites = await GetOkAsync(client, conta.Token, $"{Cartoes}/limites");

        Assert.Equal((100m, 5000m, 5000m, "BRL"),
            (limites.GetProperty("minimo").GetDecimal(), limites.GetProperty("maximo").GetDecimal(), limites.GetProperty("padrao").GetDecimal(), limites.GetProperty("moeda").GetString()));
    }
}
