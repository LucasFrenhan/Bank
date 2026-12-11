using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bandeira.Api.Application.Estornos;
using static Bandeira.Tests.Integracao.ApiBandeira;

namespace Bandeira.Tests.Integracao;

/// <summary>
/// Estornos, avisos e liberação de limite pela API (specs/027-pagamento-parcial-estorno, contracts/bandeira-api.md;
/// research R6, R7; T036, T083).
/// </summary>
public class EstornosTests(BandeiraFactory factory) : IClassFixture<BandeiraFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Cartão com uma compra confirmada; devolve (cartaoId, autorizacaoId).</summary>
    private async Task<(Guid CartaoId, Guid AutorizacaoId)> CompraConfirmadaAsync(decimal valor = 300.00m, bool confirmar = true)
    {
        var numero = NovoNumero();
        var cartao = await RegistrarAsync(factory.ClienteBank, numero, 2000.00m);
        var autorizacao = await AutorizarAsync(factory.ClienteBank, numero, valor);
        var autorizacaoId = Id(autorizacao, "autorizacaoId");
        if (confirmar)
        {
            using var confirmacao = await PostAsync(factory.ClienteBank, $"/v1/autorizacoes/{autorizacaoId}/confirmacao", null);
            Assert.Equal(HttpStatusCode.OK, confirmacao.StatusCode);
        }

        return (Id(cartao, "cartaoId"), autorizacaoId);
    }

    private Task<HttpResponseMessage> SolicitarAsync(Guid autorizacaoId, Guid chave, HttpClient? cliente = null) =>
        PostAsync(cliente ?? factory.ClienteBank, $"/v1/autorizacoes/{autorizacaoId}/estornos", null, chave);

    private static async Task<JsonElement> OkAsync(HttpResponseMessage resposta)
    {
        var texto = await resposta.Content.ReadAsStringAsync(Ct);
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, texto);
        return JsonDocument.Parse(texto).RootElement;
    }

    private async Task<List<JsonElement>> AvisosAsync(string rota = "/v1/estornos/avisos?limite=200")
    {
        using var resposta = await factory.ClienteBank.GetAsync(new Uri(rota, UriKind.Relative), Ct);
        return [.. (await OkAsync(resposta)).GetProperty("avisos").EnumerateArray()];
    }

    [Fact]
    public async Task Solicitar_Pendente_RepeticaoEOutraChaveDevolvemOMesmo()
    {
        var (_, autorizacaoId) = await CompraConfirmadaAsync();
        var chave = Guid.NewGuid();

        using var primeira = await SolicitarAsync(autorizacaoId, chave);
        var estorno = await OkAsync(primeira);
        using var repetida = await SolicitarAsync(autorizacaoId, chave);
        using var outraChave = await SolicitarAsync(autorizacaoId, Guid.NewGuid());

        Assert.Equal(("pendente", autorizacaoId), (estorno.GetProperty("situacao").GetString(), Id(estorno, "autorizacaoId")));
        Assert.Equal(Id(estorno, "estornoId"), Id(await OkAsync(repetida), "estornoId"));
        Assert.Equal(Id(estorno, "estornoId"), Id(await OkAsync(outraChave), "estornoId"));
    }

    [Fact]
    public async Task Solicitar_404_422_E400SemChave()
    {
        var (_, reservada) = await CompraConfirmadaAsync(confirmar: false);
        var (_, deOutro) = await CompraConfirmadaAsync();

        using (var inexistente = await SolicitarAsync(Guid.NewGuid(), Guid.NewGuid()))
        {
            await AssertProblemaAsync(inexistente, HttpStatusCode.NotFound, "autorizacao-nao-encontrada");
        }

        using (var outroEmissor = await SolicitarAsync(deOutro, Guid.NewGuid(), factory.ClienteOutro))
        {
            await AssertProblemaAsync(outroEmissor, HttpStatusCode.NotFound, "autorizacao-nao-encontrada");
        }

        using (var naoConfirmada = await SolicitarAsync(reservada, Guid.NewGuid()))
        {
            await AssertProblemaAsync(naoConfirmada, HttpStatusCode.UnprocessableEntity, "autorizacao-nao-confirmada");
        }

        using var semChave = await PostAsync(factory.ClienteBank, $"/v1/autorizacoes/{deOutro}/estornos", null);
        await AssertProblemaAsync(semChave, HttpStatusCode.BadRequest, "validacao");
    }

    [Fact]
    public async Task SolicitacoesSimultaneas_UmSoEstorno()
    {
        var (_, autorizacaoId) = await CompraConfirmadaAsync();

        var respostas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => SolicitarAsync(autorizacaoId, Guid.NewGuid())));
        var ids = new HashSet<Guid>();
        foreach (var resposta in respostas)
        {
            ids.Add(Id(await OkAsync(resposta), "estornoId"));
            resposta.Dispose();
        }

        Assert.Single(ids);
    }

    [Fact]
    public async Task Operador_ListaAprovaRecusa_E409NaDecisaoContraria()
    {
        var (_, primeira) = await CompraConfirmadaAsync();
        var (_, segunda) = await CompraConfirmadaAsync();
        using var r1 = await SolicitarAsync(primeira, Guid.NewGuid());
        var aprovar = Id(await OkAsync(r1), "estornoId");
        using var r2 = await SolicitarAsync(segunda, Guid.NewGuid());
        var recusar = Id(await OkAsync(r2), "estornoId");

        using (var lista = await factory.ClienteOperador.GetAsync(new Uri("/operacao/v1/estornos?situacao=pendente", UriKind.Relative), Ct))
        {
            var ids = (await OkAsync(lista)).GetProperty("estornos").EnumerateArray().Select(e => Id(e, "estornoId")).ToList();
            Assert.Contains(aprovar, ids);
            Assert.Contains(recusar, ids);
        }

        using (var aprovado = await PostAsync(factory.ClienteOperador, $"/operacao/v1/estornos/{aprovar}/aprovacao", null))
        {
            var corpo = await OkAsync(aprovado);
            Assert.Equal(("aprovado", "emissor", 300.00m), (corpo.GetProperty("situacao").GetString(), corpo.GetProperty("origem").GetString(), corpo.GetProperty("valor").GetDecimal()));
        }

        using (var repetida = await PostAsync(factory.ClienteOperador, $"/operacao/v1/estornos/{aprovar}/aprovacao", null))
        {
            Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        }

        using (var contraria = await PostAsync(factory.ClienteOperador, $"/operacao/v1/estornos/{aprovar}/recusa", new { motivo = "Não" }))
        {
            await AssertProblemaAsync(contraria, HttpStatusCode.Conflict, "estorno-ja-decidido");
        }

        using (var semMotivo = await PostAsync(factory.ClienteOperador, $"/operacao/v1/estornos/{recusar}/recusa", new { motivo = "" }))
        {
            await AssertProblemaAsync(semMotivo, HttpStatusCode.BadRequest, "validacao");
        }

        using (var recusado = await PostAsync(factory.ClienteOperador, $"/operacao/v1/estornos/{recusar}/recusa", new { motivo = "Prazo da loja" }))
        {
            Assert.Equal(("recusado", "Prazo da loja"), ((await OkAsync(recusado)).GetProperty("situacao").GetString(), (await OkAsync(recusado)).GetProperty("motivo").GetString()));
        }

        using (var inexistente = await PostAsync(factory.ClienteOperador, $"/operacao/v1/estornos/{Guid.NewGuid()}/aprovacao", null))
        {
            await AssertProblemaAsync(inexistente, HttpStatusCode.NotFound, "estorno-nao-encontrado");
        }

        using var situacaoInvalida = await factory.ClienteOperador.GetAsync(new Uri("/operacao/v1/estornos?situacao=x", UriKind.Relative), Ct);
        await AssertProblemaAsync(situacaoInvalida, HttpStatusCode.BadRequest, "validacao");
    }

    [Fact]
    public async Task Avisos_EmOrdem_SemOsRecebidos_ERecebimento204()
    {
        var (_, primeira) = await CompraConfirmadaAsync();
        var (_, segunda) = await CompraConfirmadaAsync();
        using var r1 = await SolicitarAsync(primeira, Guid.NewGuid());
        var recusado = Id(await OkAsync(r1), "estornoId");
        using var r2 = await SolicitarAsync(segunda, Guid.NewGuid());
        var aprovado = Id(await OkAsync(r2), "estornoId");
        (await PostAsync(factory.ClienteOperador, $"/operacao/v1/estornos/{recusado}/recusa", new { motivo = "Prazo da loja" })).Dispose();
        factory.Relogio.Avancar(TimeSpan.FromSeconds(1));
        (await PostAsync(factory.ClienteOperador, $"/operacao/v1/estornos/{aprovado}/aprovacao", null)).Dispose();

        var avisos = (await AvisosAsync()).Where(a => Id(a, "estornoId") == recusado || Id(a, "estornoId") == aprovado).ToList();

        Assert.Equal([recusado, aprovado], avisos.Select(a => Id(a, "estornoId")));
        Assert.Equal(("estorno-recusado", "emissor", "Prazo da loja"),
            (avisos[0].GetProperty("tipo").GetString(), avisos[0].GetProperty("origem").GetString(), avisos[0].GetProperty("motivo").GetString()));
        Assert.Equal("estorno-aprovado", avisos[1].GetProperty("tipo").GetString());
        Assert.False(avisos[1].TryGetProperty("motivo", out _));

        var avisoId = Id(avisos[0], "avisoId");
        for (var i = 0; i < 2; i++)
        {
            using var recebido = await PostAsync(factory.ClienteBank, $"/v1/estornos/avisos/{avisoId}/recebimento", null);
            Assert.Equal(HttpStatusCode.NoContent, recebido.StatusCode);
        }

        Assert.DoesNotContain(await AvisosAsync(), a => Id(a, "avisoId") == avisoId);
        using (var deOutro = await PostAsync(factory.ClienteOutro, $"/v1/estornos/avisos/{Id(avisos[1], "avisoId")}/recebimento", null))
        {
            await AssertProblemaAsync(deOutro, HttpStatusCode.NotFound, "aviso-nao-encontrado");
        }

        using var limiteInvalido = await factory.ClienteBank.GetAsync(new Uri("/v1/estornos/avisos?limite=0", UriKind.Relative), Ct);
        await AssertProblemaAsync(limiteInvalido, HttpStatusCode.BadRequest, "validacao");
    }

    [Fact]
    public async Task ChaveDeUmLado_NaoValeNoOutro_401()
    {
        using (var emissorNaOperacao = await factory.ClienteBank.GetAsync(new Uri("/operacao/v1/estornos", UriKind.Relative), Ct))
        {
            await AssertProblemaAsync(emissorNaOperacao, HttpStatusCode.Unauthorized, "nao-autenticado");
        }

        using (var operadorNoEmissor = await factory.ClienteOperador.GetAsync(new Uri("/v1/estornos/avisos", UriKind.Relative), Ct))
        {
            await AssertProblemaAsync(operadorNoEmissor, HttpStatusCode.Unauthorized, "nao-autenticado");
        }

        using var semChave = await factory.ClienteSemChave.GetAsync(new Uri("/operacao/v1/estornos", UriKind.Relative), Ct);
        await AssertProblemaAsync(semChave, HttpStatusCode.Unauthorized, "nao-autenticado");
    }

    [Fact]
    public async Task AprovacaoAutomatica_DepoisDoPrazo_GeraAviso()
    {
        var (_, autorizacaoId) = await CompraConfirmadaAsync();
        using var r = await SolicitarAsync(autorizacaoId, Guid.NewGuid());
        var estornoId = Id(await OkAsync(r), "estornoId");

        await factory.NoEscopoAsync<DecidirEstorno, int>(d => d.AprovarPendentesAsync(TimeSpan.FromHours(24), 100, CancellationToken.None));
        Assert.DoesNotContain(await AvisosAsync(), a => Id(a, "estornoId") == estornoId);

        factory.Relogio.Avancar(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));
        await factory.NoEscopoAsync<DecidirEstorno, int>(d => d.AprovarPendentesAsync(TimeSpan.FromHours(24), 100, CancellationToken.None));

        var aviso = Assert.Single(await AvisosAsync(), a => Id(a, "estornoId") == estornoId);
        Assert.Equal("estorno-aprovado", aviso.GetProperty("tipo").GetString());
    }

    /// <summary>US3: o operador inicia um estorno já aprovado, ou conclui o pendente do emissor (T083).</summary>
    [Fact]
    public async Task Operador_IniciaEstorno_OuConcluiOPendente_E404()
    {
        var (_, semPedido) = await CompraConfirmadaAsync();
        var (_, comPedido) = await CompraConfirmadaAsync();
        using var r = await SolicitarAsync(comPedido, Guid.NewGuid());
        var pendente = Id(await OkAsync(r), "estornoId");

        using (var iniciado = await PostAsync(factory.ClienteOperador, $"/operacao/v1/autorizacoes/{semPedido}/estornos", null))
        {
            var corpo = await OkAsync(iniciado);
            Assert.Equal(("aprovado", "operador"), (corpo.GetProperty("situacao").GetString(), corpo.GetProperty("origem").GetString()));
            var aviso = Assert.Single(await AvisosAsync(), a => Id(a, "estornoId") == Id(corpo, "estornoId"));
            Assert.Equal(("estorno-aprovado", "operador"), (aviso.GetProperty("tipo").GetString(), aviso.GetProperty("origem").GetString()));
        }

        using (var concluido = await PostAsync(factory.ClienteOperador, $"/operacao/v1/autorizacoes/{comPedido}/estornos", null))
        {
            var corpo = await OkAsync(concluido);
            Assert.Equal((pendente, "aprovado"), (Id(corpo, "estornoId"), corpo.GetProperty("situacao").GetString()));
        }

        using var inexistente = await PostAsync(factory.ClienteOperador, $"/operacao/v1/autorizacoes/{Guid.NewGuid()}/estornos", null);
        await AssertProblemaAsync(inexistente, HttpStatusCode.NotFound, "autorizacao-nao-encontrada");
    }

    [Fact]
    public async Task Liberacao_Idempotente_AcimaDoUtilizado_E404()
    {
        var (cartaoId, _) = await CompraConfirmadaAsync(500.00m);
        var liberacaoId = Guid.NewGuid();

        using (var primeira = await PostAsync(factory.ClienteBank, $"/v1/cartoes/{cartaoId}/liberacoes", new { liberacaoId, valor = 200.00m, moeda = "BRL" }, liberacaoId))
        {
            var corpo = await OkAsync(primeira);
            Assert.Equal((false, 1700.00m), (corpo.GetProperty("repetida").GetBoolean(), Disponivel(corpo)));
        }

        using (var repetida = await PostAsync(factory.ClienteBank, $"/v1/cartoes/{cartaoId}/liberacoes", new { liberacaoId, valor = 200.00m, moeda = "BRL" }, liberacaoId))
        {
            var corpo = await OkAsync(repetida);
            Assert.Equal((true, 1700.00m), (corpo.GetProperty("repetida").GetBoolean(), Disponivel(corpo)));
        }

        var acima = Guid.NewGuid();
        using (var resposta = await PostAsync(factory.ClienteBank, $"/v1/cartoes/{cartaoId}/liberacoes", new { liberacaoId = acima, valor = 300.01m, moeda = "BRL" }, acima))
        {
            await AssertProblemaAsync(resposta, HttpStatusCode.UnprocessableEntity, "liberacao-acima-do-utilizado");
        }

        using (var chaveDiferente = await PostAsync(factory.ClienteBank, $"/v1/cartoes/{cartaoId}/liberacoes", new { liberacaoId = Guid.NewGuid(), valor = 1.00m, moeda = "BRL" }, Guid.NewGuid()))
        {
            await AssertProblemaAsync(chaveDiferente, HttpStatusCode.BadRequest, "validacao");
        }

        var outro = Guid.NewGuid();
        using var inexistente = await PostAsync(factory.ClienteBank, $"/v1/cartoes/{Guid.NewGuid()}/liberacoes", new { liberacaoId = outro, valor = 1.00m, moeda = "BRL" }, outro);
        await AssertProblemaAsync(inexistente, HttpStatusCode.NotFound, "cartao-nao-encontrado");
        Assert.Equal(1700.00m, Disponivel(await ConsultarAsync(factory.ClienteBank, cartaoId)));
    }
}
