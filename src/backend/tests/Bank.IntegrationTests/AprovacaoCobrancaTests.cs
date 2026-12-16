using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Bank.Modulos.Cobrancas.Contratos;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Aprovação da cobrança direcionada pela API, com o cartão da destinatária e a bandeira de teste
/// (specs/028-notificacoes-clientes, US5, cenários 7 a 9; quickstart §3, passos 6 a 8; R7; T064).
/// </summary>
public class AprovacaoCobrancaTests(SemCircuitoApiFactory factory) : IClassFixture<SemCircuitoApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Bandeira.Normalizar();
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    private static string Aprovar(Guid cobrancaId) => $"{Cobrancas}/{cobrancaId}/aprovar";

    private async Task<(ContaTeste Lojista, Guid Cobranca)> EmitirParaAsync(HttpClient client, ContaTeste destinataria, decimal valor)
    {
        var lojista = await CriarLojistaAsync(factory, client);
        var json = await PostOkAsync(client, lojista.Token, Cobrancas,
            new { valor, descricao = "Pedido 1234", destinatarioDocumento = destinataria.Documento }, status: HttpStatusCode.Created);
        return (lojista, json.GetProperty("cobrancaId").GetGuid());
    }

    [Fact]
    public async Task Aprovada_EmDuasVezes_PagaComOCartaoDaDestinataria_ERepeticaoIgual()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var (lojista, cobranca) = await EmitirParaAsync(client, cartao.Conta, 300m);
        var chave = Guid.NewGuid();

        using var primeira = await PostAsync(client, cartao.Conta.Token, Aprovar(cobranca), new { parcelas = 2 }, chave);
        using var segunda = await PostAsync(client, cartao.Conta.Token, Aprovar(cobranca), new { parcelas = 2 }, chave);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (primeira.StatusCode, segunda.StatusCode));
        Assert.Equal(await primeira.Content.ReadAsStringAsync(Ct), await segunda.Content.ReadAsStringAsync(Ct));
        var pagamento = await ApiBank.LerJsonAsync(primeira);
        Assert.Equal((2, cartao.Numero[^4..]), (pagamento.GetProperty("parcelas").GetInt32(), pagamento.GetProperty("ultimosDigitosCartao").GetString()));
        Assert.Equal(pagamento.GetProperty("total").GetDecimal(), factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Utilizado);

        var json = await GetOkAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}");
        Assert.Equal("Paga", json.GetProperty("status").GetString());
        await using var contexto = factory.CriarContexto();
        Assert.Single(contexto.EventosOutbox.AsNoTracking().AsEnumerable(),
            e => e.Tipo == CobrancaPagaV1.Tipo && e.Payload.Contains(cobranca.ToString(), StringComparison.Ordinal));

        // Mesma chave com outras parcelas: divergência.
        using var outra = await PostAsync(client, cartao.Conta.Token, Aprovar(cobranca), new { parcelas = 3 }, chave);
        await ApiBank.AssertProblemaAsync(outra, HttpStatusCode.Conflict, Tipo("idempotencia-divergente"));
    }

    [Fact]
    public async Task SemCorpo_AVista()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var (_, cobranca) = await EmitirParaAsync(client, cartao.Conta, 50m);

        var pagamento = await PostOkAsync(client, cartao.Conta.Token, Aprovar(cobranca), chave: Guid.NewGuid());

        Assert.Equal(1, pagamento.GetProperty("parcelas").GetInt32());
    }

    [Fact]
    public async Task LimiteInsuficiente_422_CobrancaPendente()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 100m);
        var (lojista, cobranca) = await EmitirParaAsync(client, cartao.Conta, 200m);

        using var resposta = await PostAsync(client, cartao.Conta.Token, Aprovar(cobranca), chave: Guid.NewGuid());

        await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.UnprocessableEntity, Tipo("limite-cartao-insuficiente"));
        var json = await GetOkAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}");
        Assert.Equal(("Pendente", "LimiteInsuficiente"), (json.GetProperty("status").GetString(), json.GetProperty("ultimaRecusa").GetProperty("motivo").GetString()));
    }

    [Fact]
    public async Task CartaoPendenteDeRegistro_422_SemChamarABandeira()
    {
        using var client = factory.CreateClient();
        // A emissão direcionada exige cartão ativo: o cartão volta a pendente depois da emissão (como na migration da
        // bandeira externa, specs/025), para a recusa local da aprovação.
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var (_, cobranca) = await EmitirParaAsync(client, cartao.Conta, 10m);
        await using (var contexto = factory.CriarContextoCartoes())
        {
            await contexto.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE cartoes.cartoes SET estado = 'PendenteRegistro', registrado_em = NULL, cartao_bandeira_id = NULL WHERE usuario_id = {cartao.Conta.UsuarioId}", Ct);
        }

        var antes = ApiBandeiraExterna.Autorizacoes(factory.Bandeira);

        using var resposta = await PostAsync(client, cartao.Conta.Token, Aprovar(cobranca), chave: Guid.NewGuid());

        await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.UnprocessableEntity, Tipo("cartao-pendente-registro"));
        Assert.Equal(antes, ApiBandeiraExterna.Autorizacoes(factory.Bandeira));
    }

    [Fact]
    public async Task CartaoVencido_422_SemChamarABandeira()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        // Emitida no último dia do cartão: no dia seguinte ele venceu e a cobrança ainda está no prazo (specs/030-cobrancas-recebidas).
        var validade = DateTime.ParseExact(cartao.Validade, "MM/yy", CultureInfo.InvariantCulture);
        var vencimento = Brasilia(validade.Year, validade.Month, 1, 0, 0, 0).AddMonths(1);
        factory.Relogio.Agora = vencimento.AddHours(-1);
        var (lojista, cobranca) = await EmitirParaAsync(client, cartao.Conta, 10m);
        factory.Relogio.Agora = vencimento;
        var antes = ApiBandeiraExterna.Autorizacoes(factory.Bandeira);

        using var resposta = await PostAsync(client, cartao.Conta.Token, Aprovar(cobranca), chave: Guid.NewGuid());

        await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.UnprocessableEntity, Tipo("cartao-vencido"));
        Assert.Equal(antes, ApiBandeiraExterna.Autorizacoes(factory.Bandeira));
        Assert.Equal("CartaoVencido", (await GetOkAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}")).GetProperty("ultimaRecusa").GetProperty("motivo").GetString());
    }

    [Fact]
    public async Task TerceiroOuPorLink_404_PjSemPermissao_403()
    {
        using var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var terceiro = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 1000m);
        var (lojista, direcionada) = await EmitirParaAsync(client, cartao.Conta, 10m);
        var porLink = await EmitirAsync(client, lojista, 10m);

        using (var resposta = await PostAsync(client, terceiro.Conta.Token, Aprovar(direcionada), chave: Guid.NewGuid()))
        {
            await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.NotFound, Tipo("cobranca-nao-encontrada"));
        }

        using (var resposta = await PostAsync(client, cartao.Conta.Token, Aprovar(porLink), chave: Guid.NewGuid()))
        {
            await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.NotFound, Tipo("cobranca-nao-encontrada"));
        }

        using (var resposta = await PostAsync(client, lojista.Token, Aprovar(direcionada), chave: Guid.NewGuid()))
        {
            Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
        }

        using (var resposta = await PostAsync(client, cartao.Conta.Token, Aprovar(direcionada)))
        {
            var problema = await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.BadRequest, Tipo("validacao"));
            Assert.True(problema.GetProperty("errors").TryGetProperty("Idempotency-Key", out _));
        }
    }

    [Theory]
    [InlineData("sem-token")]
    [InlineData("adulterado")]
    public async Task SemTokenOuTokenInvalido_401(string cenario)
    {
        using var client = factory.CreateClient();
        var caminho = Aprovar(Guid.CreateVersion7());
        var claims = TokensDeTeste.Claims(Guid.CreateVersion7().ToString(), Guid.CreateVersion7().ToString());

        using var resposta = cenario == "sem-token"
            ? await client.PostAsJsonAsync(new Uri(caminho, UriKind.Relative), new { }, Ct)
            : await PostAsync(client, TokensDeTeste.Criar(factory.ChaveJwt, claims)[..^4] + "AAAA", caminho, chave: Guid.NewGuid());

        await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.Unauthorized, "urn:bank:problema:nao-autenticado");
    }
}
