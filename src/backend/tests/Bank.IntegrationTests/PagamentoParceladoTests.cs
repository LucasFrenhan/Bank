using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;

namespace Bank.IntegrationTests;

/// <summary>
/// Pagamento de cobrança parcelado (specs/026-parcelamento-compras, US1; FR-001 a FR-011; T034): a bandeira simulada
/// recebe o total com juros e a quantidade, e as parcelas são lançadas nas faturas das competências seguintes.
/// </summary>
public class PagamentoParceladoTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task TrezentosEm3x_TresFaturasDeCem_EBandeiraRecebeAsParcelas()
    {
        using var client = factory.CreateClient();
        var (cartao, lojista) = await PrepararAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 300.00m);
        var limiteAntes = await LimiteDisponivelAsync(client, cartao);

        using var resposta = await PagarAsync(client, cartao, cobranca, corpo: Corpo(cartao, 3));

        var json = await LerAsync(resposta, HttpStatusCode.OK);
        Assert.Equal((3, 300.00m, 300.00m), (json.GetProperty("parcelas").GetInt32(), json.GetProperty("total").GetDecimal(), json.GetProperty("valor").GetDecimal()));
        Assert.Equal((300.00m, 3), UltimaAutorizacao(cartao));
        foreach (var competencia in new[] { "2027-06", "2027-07", "2027-08" })
        {
            var fatura = await FaturaAsync(client, cartao, competencia);
            Assert.Equal(100.00m, fatura.GetProperty("total").GetDecimal());
        }

        // Teste independente da US1: o limite cai pelo total assim que a bandeira aprova.
        Assert.Equal(limiteAntes - 300.00m, await LimiteDisponivelAsync(client, cartao));
    }

    [Fact]
    public async Task MilEm14x_BandeiraEEventoRecebemOTotalComJuros()
    {
        using var client = factory.CreateClient();
        var (cartao, lojista) = await PrepararAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 1000.00m);

        using var resposta = await PagarAsync(client, cartao, cobranca, corpo: Corpo(cartao, 14));

        var json = await LerAsync(resposta, HttpStatusCode.OK);
        Assert.Equal((14, 1040.00m), (json.GetProperty("parcelas").GetInt32(), json.GetProperty("total").GetDecimal()));
        Assert.Equal((1040.00m, 14), UltimaAutorizacao(cartao));
        await using var contexto = factory.CriarContexto();
        var cartaoId = await CartaoIdAsync(cartao);
        var eventos = await contexto.EventosOutbox.AsNoTracking().Where(e => e.Tipo == "cartoes.compra-registrada").ToListAsync(Ct);
        var evento = Assert.Single(eventos, e => e.Payload.Contains(cartaoId.ToString(), StringComparison.Ordinal));
        Assert.Equal(1040.00m, JsonDocument.Parse(evento.Payload).RootElement.GetProperty("valor").GetDecimal());
        Assert.Equal(74.36m, (await FaturaAsync(client, cartao, "2027-06")).GetProperty("total").GetDecimal());
        Assert.Equal(74.28m, (await FaturaAsync(client, cartao, "2028-07")).GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task QuatrocentosECinquentaEm13x_TotalComArredondamentoBancario()
    {
        using var client = factory.CreateClient();
        var (cartao, lojista) = await PrepararAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 450.25m);

        using var resposta = await PagarAsync(client, cartao, cobranca, corpo: Corpo(cartao, 13));

        Assert.Equal(459.25m, (await LerAsync(resposta, HttpStatusCode.OK)).GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task SemParcelas_AVista()
    {
        using var client = factory.CreateClient();
        var (cartao, lojista) = await PrepararAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 300.00m);

        using var resposta = await PagarAsync(client, cartao, cobranca);

        var json = await LerAsync(resposta, HttpStatusCode.OK);
        Assert.Equal((1, 300.00m), (json.GetProperty("parcelas").GetInt32(), json.GetProperty("total").GetDecimal()));
        Assert.Equal(300.00m, (await FaturaAsync(client, cartao, "2027-06")).GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task CinquentaEm2x_400NoCampoParcelas_SemChamarABandeira()
    {
        using var client = factory.CreateClient();
        var (cartao, lojista) = await PrepararAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 50.00m);
        var antes = factory.Bandeira.Contar("/v1/autorizacoes", HttpMethod.Post);

        using var resposta = await PagarAsync(client, cartao, cobranca, corpo: Corpo(cartao, 2, cvv: "12"));

        var json = await LerAsync(resposta, HttpStatusCode.BadRequest);
        var erros = json.GetProperty("errors");
        Assert.Equal("Neste valor, o máximo é 1 parcela(s) de pelo menos R$ 30,00.", erros.GetProperty("parcelas")[0].GetString());
        Assert.True(erros.TryGetProperty("cvv", out _)); // acumulado com os dados do cartão (FR-005)
        Assert.Equal(antes, factory.Bandeira.Contar("/v1/autorizacoes", HttpMethod.Post));
    }

    [Fact]
    public async Task RecusaDaBandeira_NenhumaParcelaLancada()
    {
        using var client = factory.CreateClient();
        var (cartao, lojista) = await PrepararAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 300.00m);
        factory.Bandeira.MotivoForcado = "limite-insuficiente";

        using var resposta = await PagarAsync(client, cartao, cobranca, corpo: Corpo(cartao, 3));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
        await using var cartoes = factory.CriarContextoCartoes();
        var referencia = Bank.Modulos.Cartoes.Contratos.ReferenciaCobranca.De(cobranca);
        Assert.False(await cartoes.ComprasCartao.AnyAsync(c => c.CobrancaId == referencia, Ct));
        Assert.Equal(3, (await cartoes.AutorizacoesCartao.SingleAsync(a => a.CobrancaId == referencia, Ct)).Parcelas);
    }

    /// <summary>FR-011 e FR-007 da 025: a bandeira aprova, a transação do banco falha e nada fica gravado nem confirmado.</summary>
    [Fact]
    public async Task BandeiraAprovaEBancoFalha_NadaGravado_ReservaSemConfirmacao()
    {
        using var client = factory.CreateClient();
        var (cartao, lojista) = await PrepararAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 300.00m, "FALHAR-PARCELA");
        await using var contexto = factory.CriarContexto();
        await contexto.Database.ExecuteSqlRawAsync(
            """
            CREATE FUNCTION falhar_parcela_de_teste() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'falha de teste'; END; $$;
            CREATE TRIGGER tg_falha_parcela_de_teste BEFORE INSERT ON cartoes.lancamentos_fatura FOR EACH ROW WHEN (NEW.descricao = 'FALHAR-PARCELA' AND NEW.numero_parcela = 3) EXECUTE FUNCTION falhar_parcela_de_teste();
            """, Ct);

        try
        {
            using var resposta = await PagarAsync(client, cartao, cobranca, corpo: Corpo(cartao, 3));
            Assert.Equal(HttpStatusCode.InternalServerError, resposta.StatusCode);
        }
        finally
        {
            await contexto.Database.ExecuteSqlRawAsync("DROP TRIGGER tg_falha_parcela_de_teste ON cartoes.lancamentos_fatura; DROP FUNCTION falhar_parcela_de_teste();", Ct);
        }

        await using var cartoes = factory.CriarContextoCartoes();
        var referencia = Bank.Modulos.Cartoes.Contratos.ReferenciaCobranca.De(cobranca);
        Assert.False(await cartoes.AutorizacoesCartao.AnyAsync(a => a.CobrancaId == referencia, Ct));
        Assert.False(await cartoes.ComprasCartao.AnyAsync(c => c.CobrancaId == referencia, Ct));
        Assert.False(await cartoes.LancamentosFatura.AnyAsync(l => l.Descricao == "FALHAR-PARCELA", Ct));
        var reserva = Assert.Single(factory.Bandeira.Autorizacoes(), a => a.CartaoId == factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Id);
        Assert.False(reserva.Confirmada); // expira sozinha pela regra da spec 025
        Assert.Equal("Pendente", (await GetOkAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Repeticao_MesmaChave_SemNovasParcelas_EOutraQuantidade409()
    {
        using var client = factory.CreateClient();
        var (cartao, lojista) = await PrepararAsync(client);
        var cobranca = await EmitirAsync(client, lojista, 300.00m);
        var chave = Guid.NewGuid();
        using var primeira = await PagarAsync(client, cartao, cobranca, chave, Corpo(cartao, 3));
        Assert.Equal(HttpStatusCode.OK, primeira.StatusCode);

        using var repetida = await PagarAsync(client, cartao, cobranca, chave, Corpo(cartao, 3));
        using var divergente = await PagarAsync(client, cartao, cobranca, chave, Corpo(cartao, 2));

        Assert.Equal(3, (await LerAsync(repetida, HttpStatusCode.OK)).GetProperty("parcelas").GetInt32());
        Assert.Equal(Tipo("idempotencia-divergente"), (await LerAsync(divergente, HttpStatusCode.Conflict)).GetProperty("type").GetString());
        await using var cartoes = factory.CriarContextoCartoes();
        Assert.Equal(3, await cartoes.LancamentosFatura.CountAsync(l => l.Descricao == "Café Especial" && l.Valor == 100.00m
            && cartoes.ComprasCartao.Any(c => c.Id == l.CompraId && c.CobrancaId == Bank.Modulos.Cartoes.Contratos.ReferenciaCobranca.De(cobranca)), Ct));
    }

    /// <summary>PF com cartão e lojista; o relógio fica em 15/05/2027 (competência 2027-06).</summary>
    private async Task<(CartaoTeste Cartao, ContaTeste Lojista)> PrepararAsync(HttpClient client)
    {
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 5000m);
        var lojista = await CriarLojistaAsync(factory, client);
        factory.Relogio.Agora = Brasilia(2027, 5, 15);
        return (cartao, lojista);
    }

    private static object Corpo(CartaoTeste cartao, int parcelas, string? cvv = null) =>
        new { nomeTitularCartao = "LUCAS SILVA", numeroCartao = cartao.Numero, validade = cartao.Validade, cvv = cvv ?? cartao.Cvv, parcelas };

    private static async Task<JsonElement> LerAsync(HttpResponseMessage resposta, HttpStatusCode status)
    {
        var texto = await resposta.Content.ReadAsStringAsync(Ct);
        Assert.True(status == resposta.StatusCode, texto);
        return JsonDocument.Parse(texto).RootElement;
    }

    /// <summary>Valor e parcelas do último pedido de autorização à bandeira para o número do cartão.</summary>
    private (decimal Valor, int Parcelas) UltimaAutorizacao(CartaoTeste cartao)
    {
        var corpo = factory.Bandeira.Recebidas
            .Where(r => r.Metodo == HttpMethod.Post && r.Rota.EndsWith("/v1/autorizacoes", StringComparison.Ordinal) && r.Corpo!.Contains(cartao.Numero, StringComparison.Ordinal))
            .Select(r => JsonDocument.Parse(r.Corpo!).RootElement)
            .Last();
        return (corpo.GetProperty("valor").GetDecimal(), corpo.GetProperty("parcelas").GetInt32());
    }

    private async Task<Guid> CartaoIdAsync(CartaoTeste cartao)
    {
        await using var cartoes = factory.CriarContextoCartoes();
        var usuario = Bank.Modulos.Identidade.Contratos.UsuarioId.De(cartao.Conta.UsuarioId);
        return (await cartoes.Cartoes.AsNoTracking().SingleAsync(c => c.UsuarioId == usuario, Ct)).Id.Valor;
    }
}
