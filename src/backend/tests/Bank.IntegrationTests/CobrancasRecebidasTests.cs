using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>Lista das cobranças direcionadas à PF (specs/030-cobrancas-recebidas, US2; FR-012 a FR-014; R6; T026).</summary>
public class CobrancasRecebidasTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private const string Recebidas = "/api/v1/cobrancas/recebidas";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    private static async Task<Guid> EmitirParaAsync(HttpClient client, ContaTeste lojista, ContaTeste destinataria, int prazoDias = 7, decimal valor = 10m) =>
        (await PostOkAsync(client, lojista.Token, Cobrancas,
            new { valor, descricao = "Pedido", destinatarioDocumento = destinataria.Documento, prazoDias }, status: HttpStatusCode.Created)).GetProperty("cobrancaId").GetGuid();

    private static async Task<(Guid[] Ids, int Total)> ListarAsync(HttpClient client, ContaTeste conta, string consulta = "")
    {
        var json = await GetOkAsync(client, conta.Token, Recebidas + consulta);
        return ([.. json.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("cobrancaId").GetGuid())], json.GetProperty("totalItens").GetInt32());
    }

    [Fact]
    public async Task DasMaisNovasParaAsMaisAntigas_ComPaginas_SoAsDirecionadasAoUsuario()
    {
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var pf = await CriarPfComCartaoAsync(factory, client);
        var outra = await CriarPfComCartaoAsync(factory, client);
        var ids = new List<Guid>();
        for (var i = 0; i < 25; i++)
        {
            ids.Add(await EmitirParaAsync(client, lojista, pf.Conta));
        }

        var daOutra = await EmitirParaAsync(client, lojista, outra.Conta);
        await ComprarAsync(client, pf, lojista, 5m); // por link, paga pelo usuário
        ids.Reverse();

        var primeira = await ListarAsync(client, pf.Conta);
        var segunda = await ListarAsync(client, pf.Conta, "?pagina=2");

        Assert.Equal((20, 25, 25), (primeira.Ids.Length, primeira.Total, segunda.Total));
        Assert.Equal(ids, primeira.Ids.Concat(segunda.Ids));
        Assert.Equal([daOutra], (await ListarAsync(client, outra.Conta)).Ids);
    }

    [Fact]
    public async Task Filtro_PelasCincoSituacoes_ComAVencidaEmExpirada()
    {
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var pf = await CriarPfComCartaoAsync(factory, client);
        factory.Relogio.Agora = Brasilia(2031, 3, 10);
        var vencida = await EmitirParaAsync(client, lojista, pf.Conta, prazoDias: 1);
        var pendente = await EmitirParaAsync(client, lojista, pf.Conta);
        var paga = await EmitirParaAsync(client, lojista, pf.Conta);
        var cancelada = await EmitirParaAsync(client, lojista, pf.Conta);
        var recusada = await EmitirParaAsync(client, lojista, pf.Conta);
        await PostOkAsync(client, pf.Conta.Token, $"{Cobrancas}/{paga}/aprovar", chave: Guid.NewGuid());
        await PostOkAsync(client, lojista.Token, $"{Cobrancas}/{cancelada}/cancelar");
        await using (var contexto = factory.CriarContextoCobrancas())
        {
            await contexto.Database.ExecuteSqlInterpolatedAsync($"UPDATE cobrancas.cobrancas SET status = 'Recusada', recusada_em = criado_em WHERE id = {recusada}", Ct);
        }

        factory.Relogio.Agora = Brasilia(2031, 3, 12);

        foreach (var (status, esperada) in new[] { ("Pendente", pendente), ("Paga", paga), ("Cancelada", cancelada), ("Recusada", recusada), ("Expirada", vencida) })
        {
            var (ids, total) = await ListarAsync(client, pf.Conta, $"?status={status}");
            Assert.Equal((esperada, 1), (Assert.Single(ids), total));
        }

        var itens = (await GetOkAsync(client, pf.Conta.Token, Recebidas)).GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal(5, itens.Count);
        var daVencida = itens.Single(i => i.GetProperty("cobrancaId").GetGuid() == vencida);
        Assert.Equal(("Expirada", "2031-03-11"), (daVencida.GetProperty("status").GetString(), daVencida.GetProperty("validaAte").GetString()));
    }

    [Theory]
    [InlineData("?status=pendente", "status")]
    [InlineData("?pagina=0", "pagina")]
    [InlineData("?tamanhoPagina=101", "tamanhoPagina")]
    public async Task ParametroInvalido_400NoCampo(string consulta, string campo)
    {
        using var client = factory.CreateClient();
        var pf = await CriarPfAsync(client);

        using var resposta = await GetComTokenAsync(client, pf.Token, Recebidas + consulta);

        var json = await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.BadRequest, Tipo("validacao"));
        Assert.Equal([campo], json.GetProperty("errors").EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task SemToken_401_Pj_403()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);

        using var semToken = await client.GetAsync(new Uri(Recebidas, UriKind.Relative), Ct);
        using var daPj = await GetComTokenAsync(client, pj.Token, Recebidas);

        await ApiBank.AssertProblemaAsync(semToken, HttpStatusCode.Unauthorized, Tipo("nao-autenticado"));
        await ApiBank.AssertProblemaAsync(daPj, HttpStatusCode.Forbidden, Tipo("acesso-negado"));
    }
}
