using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiNotificacoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Caixa de notificações pela API (specs/028-notificacoes-clientes, US1; FR-016–FR-022; SC-002): lista, contagem,
/// marcação, isolamento entre usuários e retenção, com notificações gravadas direto no banco.
/// </summary>
public class NotificacoesClienteTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task VinteECinco_CincoNaoLidas_ListaContaEMarca()
    {
        using var client = factory.CreateClient();
        var ana = await CriarPfAsync(client);
        var bruno = await CriarPfAsync(client);
        var ids = await GravarAsync(factory, ana.UsuarioId, Recentes(25), lidas: 20);
        await GravarAsync(factory, bruno.UsuarioId, Recentes(3));

        var pagina = await GetOkAsync(client, ana.Token, Notificacoes);
        Assert.Equal(["itens", "paginaAtual", "tamanhoPagina", "totalItens"], pagina.EnumerateObject().Select(p => p.Name));
        Assert.Equal((1, 20, 25), (pagina.GetProperty("paginaAtual").GetInt32(), pagina.GetProperty("tamanhoPagina").GetInt32(), pagina.GetProperty("totalItens").GetInt32()));
        var itens = pagina.GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal(ids.AsEnumerable().Reverse().Take(20), itens.Select(i => i.GetProperty("notificacaoId").GetGuid()));
        var primeiro = itens[0];
        Assert.Equal(["notificacaoId", "tipo", "titulo", "mensagem", "recurso", "criadoEm", "lidaEm"], primeiro.EnumerateObject().Select(p => p.Name));
        Assert.Equal(("TransferenciaRecebida", "Transferência recebida", "Você recebeu R$ 10,00 de Ana Souza."),
            (primeiro.GetProperty("tipo").GetString(), primeiro.GetProperty("titulo").GetString(), primeiro.GetProperty("mensagem").GetString()));
        Assert.Equal("transferencia", primeiro.GetProperty("recurso").GetProperty("tipo").GetString());
        Assert.Equal(JsonValueKind.Null, primeiro.GetProperty("lidaEm").ValueKind);

        var naoLidas = await GetOkAsync(client, ana.Token, $"{Notificacoes}?somenteNaoLidas=true");
        Assert.Equal(5, naoLidas.GetProperty("totalItens").GetInt32());
        Assert.Equal(5, (await GetOkAsync(client, ana.Token, Contagem)).GetProperty("naoLidas").GetInt32());

        var marcada = await PostOkAsync(client, ana.Token, MarcarLida(ids[^1]));
        var lidaEm = marcada.GetProperty("lidaEm").GetDateTimeOffset();
        Assert.Equal(ids[^1], marcada.GetProperty("notificacaoId").GetGuid());
        Assert.Equal(4, (await GetOkAsync(client, ana.Token, Contagem)).GetProperty("naoLidas").GetInt32());
        Assert.Equal(lidaEm, (await PostOkAsync(client, ana.Token, MarcarLida(ids[^1]))).GetProperty("lidaEm").GetDateTimeOffset());

        Assert.Equal(4, (await PostOkAsync(client, ana.Token, MarcarTodas)).GetProperty("marcadas").GetInt32());
        Assert.Equal(0, (await GetOkAsync(client, ana.Token, Contagem)).GetProperty("naoLidas").GetInt32());
        Assert.Equal(0, (await PostOkAsync(client, ana.Token, MarcarTodas)).GetProperty("marcadas").GetInt32());
        Assert.Equal(3, (await GetOkAsync(client, bruno.Token, Contagem)).GetProperty("naoLidas").GetInt32());
    }

    [Fact]
    public async Task SegundaPagina_EAlemDoFim()
    {
        using var client = factory.CreateClient();
        var ana = await CriarPfAsync(client);
        var ids = await GravarAsync(factory, ana.UsuarioId, Recentes(25));

        var segunda = await GetOkAsync(client, ana.Token, $"{Notificacoes}?pagina=2");
        Assert.Equal(ids.Take(5).Reverse(), segunda.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("notificacaoId").GetGuid()));

        var alem = await GetOkAsync(client, ana.Token, $"{Notificacoes}?pagina=9&tamanhoPagina=10");
        Assert.Empty(alem.GetProperty("itens").EnumerateArray());
        Assert.Equal(25, alem.GetProperty("totalItens").GetInt32());
    }

    [Theory]
    [InlineData("tamanhoPagina=0", "tamanhoPagina")]
    [InlineData("tamanhoPagina=101", "tamanhoPagina")]
    [InlineData("pagina=0", "pagina")]
    [InlineData("somenteNaoLidas=talvez", "somenteNaoLidas")]
    public async Task Listar_EntradaInvalida_400NoCampo(string query, string campo)
    {
        using var client = factory.CreateClient();
        var ana = await CriarPfAsync(client);

        using var resposta = await GetComTokenAsync(client, ana.Token, $"{Notificacoes}?{query}");

        var json = await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.BadRequest);
        Assert.True(json.GetProperty("errors").TryGetProperty(campo, out _));
    }

    [Fact]
    public async Task MarcarDeOutroUsuario_404IgualAoInexistente()
    {
        using var client = factory.CreateClient();
        var ana = await CriarPfAsync(client);
        var bruno = await CriarPfAsync(client);
        var deBruno = (await GravarAsync(factory, bruno.UsuarioId, Recentes(1)))[0];

        using var outro = await PostAsync(client, ana.Token, MarcarLida(deBruno));
        using var inexistente = await PostAsync(client, ana.Token, MarcarLida(Guid.CreateVersion7()));

        var a = await ApiBank.AssertProblemaAsync(outro, HttpStatusCode.NotFound, Tipo("notificacao-nao-encontrada"));
        var b = await ApiBank.AssertProblemaAsync(inexistente, HttpStatusCode.NotFound, Tipo("notificacao-nao-encontrada"));
        Assert.Equal((a.GetProperty("title").GetString(), a.GetProperty("detail").GetString()), (b.GetProperty("title").GetString(), b.GetProperty("detail").GetString()));
        Assert.Equal(1, (await GetOkAsync(client, bruno.Token, Contagem)).GetProperty("naoLidas").GetInt32());
    }

    [Fact]
    public async Task MarcarComIdInvalido_400()
    {
        using var client = factory.CreateClient();
        var ana = await CriarPfAsync(client);

        using var resposta = await PostAsync(client, ana.Token, $"{Notificacoes}/abc/lida");

        var json = await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.BadRequest);
        Assert.True(json.GetProperty("errors").TryGetProperty("notificacaoId", out _));
    }

    [Fact]
    public async Task ForaDaRetencao_InvisivelEmTudo()
    {
        using var client = factory.CreateClient();
        var ana = await CriarPfAsync(client);
        var agora = DateTimeOffset.UtcNow;
        var antiga = (await GravarAsync(factory, ana.UsuarioId, [agora.AddDays(-91)]))[0];
        await GravarAsync(factory, ana.UsuarioId, [agora.AddDays(-89)]);

        Assert.Equal(1, (await GetOkAsync(client, ana.Token, Notificacoes)).GetProperty("totalItens").GetInt32());
        Assert.Equal(1, (await GetOkAsync(client, ana.Token, Contagem)).GetProperty("naoLidas").GetInt32());
        using var marcar = await PostAsync(client, ana.Token, MarcarLida(antiga));
        await ApiBank.AssertProblemaAsync(marcar, HttpStatusCode.NotFound, Tipo("notificacao-nao-encontrada"));
        Assert.Equal(1, (await PostOkAsync(client, ana.Token, MarcarTodas)).GetProperty("marcadas").GetInt32());
    }

    /// <summary>Fatura com competência e sequência; os outros recursos com os dois nulos (specs/029-notificacoes-frontend, R2; T006).</summary>
    [Fact]
    public async Task Fatura_TrazCompetenciaESequencia_OutrosRecursosNulos()
    {
        using var client = factory.CreateClient();
        var ana = await CriarPfAsync(client);
        var bruno = await CriarPfAsync(client);
        var faturas = await GravarFaturasAsync(factory, ana.UsuarioId, (new DateOnly(2026, 12, 1), 1), (new DateOnly(2026, 12, 1), 2));
        var faturaDoBruno = (await GravarFaturasAsync(factory, bruno.UsuarioId, (new DateOnly(2026, 11, 1), 1)))[0];
        var instantes = Recentes(4).ToList();
        var transferencia = (await GravarAsync(factory, ana.UsuarioId, [instantes[0]]))[0];
        var primeira = await GravarFaturaFechadaAsync(factory, ana.UsuarioId, faturas[0], instantes[1]);
        var adiantada = await GravarFaturaFechadaAsync(factory, ana.UsuarioId, faturas[1], instantes[2]);
        var alheia = await GravarFaturaFechadaAsync(factory, ana.UsuarioId, faturaDoBruno, instantes[3]);

        var itens = (await GetOkAsync(client, ana.Token, Notificacoes)).GetProperty("itens").EnumerateArray()
            .ToDictionary(i => i.GetProperty("notificacaoId").GetGuid(), i => i.GetProperty("recurso"));

        Assert.Equal(["tipo", "id", "competencia", "sequencia"], itens[primeira].EnumerateObject().Select(p => p.Name));
        Assert.Equal(("fatura", "2026-12", 1), (itens[primeira].GetProperty("tipo").GetString(), itens[primeira].GetProperty("competencia").GetString(), itens[primeira].GetProperty("sequencia").GetInt32()));
        Assert.Equal(("2026-12", 2), (itens[adiantada].GetProperty("competencia").GetString(), itens[adiantada].GetProperty("sequencia").GetInt32()));
        foreach (var semLocalizacao in new[] { transferencia, alheia })
        {
            Assert.Equal(JsonValueKind.Null, itens[semLocalizacao].GetProperty("competencia").ValueKind);
            Assert.Equal(JsonValueKind.Null, itens[semLocalizacao].GetProperty("sequencia").ValueKind);
        }

        var marcada = (await PostOkAsync(client, ana.Token, MarcarLida(adiantada))).GetProperty("recurso");
        Assert.Equal(("2026-12", 2), (marcada.GetProperty("competencia").GetString(), marcada.GetProperty("sequencia").GetInt32()));
        var transferenciaMarcada = (await PostOkAsync(client, ana.Token, MarcarLida(transferencia))).GetProperty("recurso");
        Assert.Equal(JsonValueKind.Null, transferenciaMarcada.GetProperty("competencia").ValueKind);
    }

    public static TheoryData<string, string> Rotas() => new()
    {
        { "GET", Notificacoes },
        { "GET", Contagem },
        { "POST", MarcarLida(Guid.CreateVersion7()) },
        { "POST", MarcarTodas },
    };

    [Theory]
    [MemberData(nameof(Rotas))]
    public async Task SemTokenOuTokenInvalido_401(string metodo, string rota)
    {
        using var client = factory.CreateClient();

        foreach (var token in new string?[] { null, "token-invalido" })
        {
            using var requisicao = new HttpRequestMessage(new HttpMethod(metodo), new Uri(rota, UriKind.Relative));
            if (token is not null)
            {
                requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var resposta = await client.SendAsync(requisicao, Ct);
            await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.Unauthorized, "urn:bank:problema:nao-autenticado");
        }
    }
}
