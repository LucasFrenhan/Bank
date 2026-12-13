using System.Net;
using System.Text.Json;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>Emissão, consulta, lista e cancelamento (specs/014-cartao-credito-cobrancas, US2; FR-009 a FR-013).</summary>
public class CobrancasTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>
{
    [Fact]
    public async Task Emitir_201_Pendente()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);

        var json = await PostOkAsync(client, pj.Token, Cobrancas, new { valor = 299.90m, descricao = "  Café Especial " }, status: HttpStatusCode.Created);

        Assert.Equal(
            ["cobrancaId", "codigo", "lojista", "valor", "descricao", "status", "criadoEm", "pagaEm", "canceladaEm", "pagamento", "ultimaRecusa", "estorno", "estornoDisponivel", "tipo", "destinatario"],
            json.EnumerateObject().Select(p => p.Name));
        Assert.Equal(("link", JsonValueKind.Null), (json.GetProperty("tipo").GetString(), json.GetProperty("destinatario").ValueKind));
        Assert.Equal(("299.90", "Café Especial", "Pendente"), (json.GetProperty("valor").GetRawText(), json.GetProperty("descricao").GetString(), json.GetProperty("status").GetString()));
        var lojista = json.GetProperty("lojista");
        Assert.Equal((pj.UsuarioId, "Empresa Exemplo Ltda", pj.Documento), (lojista.GetProperty("usuarioId").GetGuid(), lojista.GetProperty("nome").GetString(), lojista.GetProperty("documento").GetString()));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, json.GetProperty("pagamento").ValueKind);
        Assert.Matches("^[2-9A-HJKMNP-TV-Z]{4}-[2-9A-HJKMNP-TV-Z]{4}$", json.GetProperty("codigo").GetString());
    }

    /// <summary>Código curto (specs/015-frontend-cartao-credito, FR-009a e FR-009b).</summary>
    [Fact]
    public async Task ConsultarPorCodigo_MesmaRespostaEVisibilidadeDaConsultaPorId()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var pagador = await CriarPfComCartaoAsync(factory, client);
        var terceiro = await CriarPfAsync(client);
        var outraPj = await CriarPjAsync(client);
        var cobranca = await EmitirAsync(client, pj);
        var codigo = (await GetOkAsync(client, pj.Token, $"{Cobrancas}/{cobranca}")).GetProperty("codigo").GetString()!;
        string[] formas = [codigo, codigo.ToLowerInvariant(), codigo.Replace("-", "", StringComparison.Ordinal), Uri.EscapeDataString(" " + codigo.Replace("-", " ", StringComparison.Ordinal) + " ")];

        (await PagarAsync(client, pagador, cobranca, corpo: pagador.Corpo(cvv: pagador.Cvv == "000" ? "001" : "000"))).Dispose();
        await VerificarAsync();
        (await PagarAsync(client, pagador, cobranca)).Dispose();
        await VerificarAsync();

        Assert.Equal(codigo, (await GetOkAsync(client, pj.Token, MinhasCobrancas)).GetProperty("itens")[0].GetProperty("codigo").GetString());

        async Task VerificarAsync()
        {
            foreach (var token in new[] { pj.Token, pagador.Conta.Token, terceiro.Token, outraPj.Token })
            {
                var porId = (await GetOkAsync(client, token, $"{Cobrancas}/{cobranca}")).GetRawText();
                foreach (var forma in formas)
                {
                    Assert.Equal(porId, (await GetOkAsync(client, token, $"{Cobrancas}/codigo/{forma}")).GetRawText());
                }
            }
        }
    }

    [Theory]
    [InlineData("22222222")]
    [InlineData("7K3F9QX")]
    [InlineData("0000-0000")]
    [InlineData("019a8f77-1111-7890-abcd-ef1234567890")]
    [InlineData("%20")]
    public async Task ConsultarPorCodigo_MalformadoOuInexistente_404(string codigo)
    {
        using var client = factory.CreateClient();
        var pf = await CriarPfAsync(client);

        using var resposta = await GetComTokenAsync(client, pf.Token, $"{Cobrancas}/codigo/{codigo}");

        await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.NotFound, Tipo("cobranca-nao-encontrada"));
    }

    /// <summary>A colisão no banco vira um resultado, para o caso de uso sortear outro código (research R1).</summary>
    [Fact]
    public async Task CodigoRepetido_ViraResultadoDaUnidadeDeTrabalho()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        await using var escopo = factory.Services.CreateAsyncScope();
        var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeCobrancas>();
        var repositorio = escopo.ServiceProvider.GetRequiredService<ICobrancaRepositorio>();
        var codigo = CodigoCobranca.Novo();

        Assert.Equal(ResultadoGravacao.Ok, await GravarAsync());
        Assert.Equal(ResultadoGravacao.CodigoDeCobrancaDuplicado, await GravarAsync());

        async Task<ResultadoGravacao> GravarAsync()
        {
            var ct = TestContext.Current.CancellationToken;
            await unidade.IniciarAsync(ct);
            repositorio.Adicionar(Cobranca.Emitir(UsuarioId.De(pj.UsuarioId), CarteiraId.De(pj.CarteiraId), ValorMonetario.Criar(1m).Valor, "x", codigo, DateTimeOffset.UtcNow, "Loja"));
            return await unidade.ConfirmarAsync(ct);
        }
    }

    [Fact]
    public async Task Cancelar_MantemOCodigo()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var emitida = await PostOkAsync(client, pj.Token, Cobrancas, new { valor = 1m, descricao = "x" }, status: HttpStatusCode.Created);

        var cancelada = await PostOkAsync(client, pj.Token, $"{Cobrancas}/{emitida.GetProperty("cobrancaId").GetGuid()}/cancelar");

        Assert.Equal(emitida.GetProperty("codigo").GetString(), cancelada.GetProperty("codigo").GetString());
    }

    public static TheoryData<object, string[]> Invalidas() => new()
    {
        { new { valor = 0m, descricao = "x" }, ["valor"] },
        { new { valor = -1m, descricao = "x" }, ["valor"] },
        { new { valor = 1.999m, descricao = "x" }, ["valor"] },
        { new { valor = 10000000000000000m, descricao = "x" }, ["valor"] },
        { new { descricao = "x" }, ["valor"] },
        { new { valor = 1m, descricao = "" }, ["descricao"] },
        { new { valor = 1m, descricao = "   " }, ["descricao"] },
        { new { valor = 1m }, ["descricao"] },
        { new { valor = 1m, descricao = new string('a', 201) }, ["descricao"] },
        { new { valor = 0m, descricao = "" }, ["valor", "descricao"] },
    };

    [Theory]
    [MemberData(nameof(Invalidas))]
    public async Task Emitir_Invalida_400PorCampo(object corpo, string[] campos)
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);

        using var resposta = await PostAsync(client, pj.Token, Cobrancas, corpo);

        var json = await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.BadRequest, Tipo("validacao"));
        Assert.Equal(campos.Order(StringComparer.Ordinal), json.GetProperty("errors").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Consultar_PagamentoERecusaSoParaQuemPodeVer()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var pagador = await CriarPfComCartaoAsync(factory, client);
        var terceiro = await CriarPfAsync(client);
        var outraPj = await CriarPjAsync(client);
        var cobranca = await EmitirAsync(client, pj);
        (await PagarAsync(client, pagador, cobranca, corpo: pagador.Corpo(cvv: pagador.Cvv == "000" ? "001" : "000"))).Dispose();

        var recusadaPj = await GetOkAsync(client, pj.Token, $"{Cobrancas}/{cobranca}");
        Assert.Equal("CartaoNaoAutorizado", recusadaPj.GetProperty("ultimaRecusa").GetProperty("motivo").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await GetOkAsync(client, pagador.Conta.Token, $"{Cobrancas}/{cobranca}")).GetProperty("ultimaRecusa").ValueKind);

        (await PagarAsync(client, pagador, cobranca)).Dispose();

        foreach (var token in new[] { pj.Token, pagador.Conta.Token })
        {
            var pagamento = (await GetOkAsync(client, token, $"{Cobrancas}/{cobranca}")).GetProperty("pagamento");
            Assert.Equal((pagador.UltimosDigitos, "Visa"), (pagamento.GetProperty("ultimosDigitosCartao").GetString(), pagamento.GetProperty("bandeira").GetProperty("nome").GetString()));
            Assert.Matches("^[A-Z0-9]{6}$", pagamento.GetProperty("codigoAutorizacao").GetString());
        }

        foreach (var token in new[] { terceiro.Token, outraPj.Token })
        {
            var json = await GetOkAsync(client, token, $"{Cobrancas}/{cobranca}");
            Assert.Equal("Paga", json.GetProperty("status").GetString());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, json.GetProperty("pagamento").ValueKind);
            Assert.Equal(System.Text.Json.JsonValueKind.Null, json.GetProperty("ultimaRecusa").ValueKind);
        }

        // A identidade do pagador nunca aparece, nem para o lojista.
        var corpo = (await GetOkAsync(client, pj.Token, $"{Cobrancas}/{cobranca}")).GetRawText();
        Assert.DoesNotContain(pagador.Conta.UsuarioId.ToString(), corpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(pagador.Conta.Documento, corpo, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("abc", HttpStatusCode.BadRequest, "validacao")]
    [InlineData("00000000-0000-0000-0000-000000000000", HttpStatusCode.BadRequest, "validacao")]
    [InlineData("019a8f77-1111-7890-abcd-ef1234567890", HttpStatusCode.NotFound, "cobranca-nao-encontrada")]
    public async Task ConsultarECancelar_IdInvalidoOuInexistente(string id, HttpStatusCode status, string codigo)
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);

        using var consulta = await GetComTokenAsync(client, pj.Token, $"{Cobrancas}/{id}");
        using var cancelamento = await PostAsync(client, pj.Token, $"{Cobrancas}/{id}/cancelar");

        await ApiBank.AssertProblemaAsync(consulta, status, Tipo(codigo));
        await ApiBank.AssertProblemaAsync(cancelamento, status, Tipo(codigo));
    }

    [Fact]
    public async Task Listar_SoAsProprias_DasMaisNovasParaAsMaisAntigas_ComFiltroEPaginas()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var outra = await CriarPjAsync(client);
        await EmitirAsync(client, outra);
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add(await EmitirAsync(client, pj, 10m + i));
        }

        await PostOkAsync(client, pj.Token, $"{Cobrancas}/{ids[1]}/cancelar");
        ids.Reverse();

        var todas = await GetOkAsync(client, pj.Token, MinhasCobrancas);
        Assert.Equal(ids, todas.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("cobrancaId").GetGuid()));
        Assert.Equal((1, 20, 5), (todas.GetProperty("paginaAtual").GetInt32(), todas.GetProperty("tamanhoPagina").GetInt32(), todas.GetProperty("totalItens").GetInt32()));

        var pendentes = await GetOkAsync(client, pj.Token, MinhasCobrancas + "?status=Pendente&pagina=2&tamanhoPagina=3");
        Assert.Equal(4, pendentes.GetProperty("totalItens").GetInt32());
        Assert.Single(pendentes.GetProperty("itens").EnumerateArray());

        var canceladas = await GetOkAsync(client, pj.Token, MinhasCobrancas + "?status=Cancelada");
        Assert.Equal(ids[3], Assert.Single(canceladas.GetProperty("itens").EnumerateArray()).GetProperty("cobrancaId").GetGuid());
    }

    [Theory]
    [InlineData("?status=pendente", "status")]
    [InlineData("?status=1", "status")]
    [InlineData("?pagina=0", "pagina")]
    [InlineData("?tamanhoPagina=101", "tamanhoPagina")]
    public async Task Listar_ParametroInvalido_400(string consulta, string campo)
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);

        using var resposta = await GetComTokenAsync(client, pj.Token, MinhasCobrancas + consulta);

        var json = await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.BadRequest, Tipo("validacao"));
        Assert.True(json.GetProperty("errors").TryGetProperty(campo, out _));
    }

    [Fact]
    public async Task Cancelar_Pendente_FicaCanceladaENaoPodeSerPaga()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var pagador = await CriarPfComCartaoAsync(factory, client);
        var cobranca = await EmitirAsync(client, pj);

        var json = await PostOkAsync(client, pj.Token, $"{Cobrancas}/{cobranca}/cancelar");

        Assert.Equal("Cancelada", json.GetProperty("status").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.String, json.GetProperty("canceladaEm").ValueKind);
        using var pagamento = await PagarAsync(client, pagador, cobranca);
        await ApiBank.AssertProblemaAsync(pagamento, HttpStatusCode.Conflict, Tipo("cobranca-nao-pendente"));
        using var deNovo = await PostAsync(client, pj.Token, $"{Cobrancas}/{cobranca}/cancelar");
        await ApiBank.AssertProblemaAsync(deNovo, HttpStatusCode.Conflict, Tipo("cobranca-nao-pendente"));
    }

    [Fact]
    public async Task Cancelar_PagaOuDeOutraPj_Recusa()
    {
        using var client = factory.CreateClient();
        var pj = await CriarPjAsync(client);
        var outra = await CriarPjAsync(client);
        var pagador = await CriarPfComCartaoAsync(factory, client);
        var paga = await ComprarAsync(client, pagador, pj, 10m);
        var pendente = await EmitirAsync(client, pj);

        using var respostaPaga = await PostAsync(client, pj.Token, $"{Cobrancas}/{paga}/cancelar");
        await ApiBank.AssertProblemaAsync(respostaPaga, HttpStatusCode.Conflict, Tipo("cobranca-nao-pendente"));
        using var alheia = await PostAsync(client, outra.Token, $"{Cobrancas}/{pendente}/cancelar");
        await ApiBank.AssertProblemaAsync(alheia, HttpStatusCode.NotFound, Tipo("cobranca-nao-encontrada"));
        Assert.Equal("Pendente", (await GetOkAsync(client, pj.Token, $"{Cobrancas}/{pendente}")).GetProperty("status").GetString());
    }

    // Cobrança direcionada (specs/028-notificacoes-clientes, US5, cenários 1 a 6; contracts/bank-api.md §2; T051).

    private async Task<(ContaTeste Lojista, CartaoTeste Destinataria, JsonElement Cobranca)> EmitirDirecionadaAsync(HttpClient client)
    {
        var pj = await CriarLojistaAsync(factory, client);
        var pf = await CriarPfComCartaoAsync(factory, client);
        var json = await PostOkAsync(client, pj.Token, Cobrancas,
            new { valor = 250m, descricao = "Pedido 1234", destinatarioDocumento = pf.Conta.Documento }, status: HttpStatusCode.Created);
        return (pj, pf, json);
    }

    [Fact]
    public async Task Direcionada_201_TipoEDestinatarioMascarado_TambemEmMinhas()
    {
        using var client = factory.CreateClient();

        var (pj, pf, json) = await EmitirDirecionadaAsync(client);

        Assert.Equal("direcionada", json.GetProperty("tipo").GetString());
        var destinatario = json.GetProperty("destinatario");
        Assert.Equal(["usuarioId", "nome", "documento"], destinatario.EnumerateObject().Select(p => p.Name));
        Assert.Equal(pf.Conta.UsuarioId, destinatario.GetProperty("usuarioId").GetGuid());
        var documento = destinatario.GetProperty("documento").GetString()!;
        Assert.DoesNotContain(pf.Conta.Documento, documento, StringComparison.Ordinal);
        Assert.Contains('•', documento);

        var item = (await GetOkAsync(client, pj.Token, MinhasCobrancas)).GetProperty("itens")[0];
        Assert.Equal(("direcionada", pf.Conta.UsuarioId), (item.GetProperty("tipo").GetString(), item.GetProperty("destinatario").GetProperty("usuarioId").GetGuid()));
    }

    [Fact]
    public async Task Direcionada_DestinatarioInvalido_400NoCampo_SemCriar()
    {
        using var client = factory.CreateClient();
        var pj = await CriarLojistaAsync(factory, client);
        var outraPj = await CriarPjAsync(client);
        var pfSemCartao = await CriarPfAsync(client);

        foreach (var documento in new[] { Dados.Cpf(), outraPj.Documento, pfSemCartao.Documento })
        {
            using var resposta = await PostAsync(client, pj.Token, Cobrancas, new { valor = 10m, descricao = "x", destinatarioDocumento = documento });

            var problema = await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.BadRequest, Tipo("validacao"));
            Assert.Equal(["destinatarioDocumento"], problema.GetProperty("errors").EnumerateObject().Select(p => p.Name));
        }

        Assert.Equal(0, (await GetOkAsync(client, pj.Token, MinhasCobrancas)).GetProperty("itens").GetArrayLength());
    }

    [Fact]
    public async Task Direcionada_Terceiro404_Destinataria409NoPagar_LojistaEDestinatariaVeem()
    {
        using var client = factory.CreateClient();
        var (pj, pf, json) = await EmitirDirecionadaAsync(client);
        var terceiro = await CriarPfComCartaoAsync(factory, client);
        var id = json.GetProperty("cobrancaId").GetGuid();
        var codigo = json.GetProperty("codigo").GetString();

        foreach (var caminho in new[] { $"{Cobrancas}/{id}", $"{Cobrancas}/codigo/{codigo}" })
        {
            using var consulta = await GetComTokenAsync(client, terceiro.Conta.Token, caminho);
            await ApiBank.AssertProblemaAsync(consulta, HttpStatusCode.NotFound, Tipo("cobranca-nao-encontrada"));
            await GetOkAsync(client, pj.Token, caminho);
            await GetOkAsync(client, pf.Conta.Token, caminho);
        }

        using (var pagamento = await PagarAsync(client, terceiro, id))
        {
            await ApiBank.AssertProblemaAsync(pagamento, HttpStatusCode.NotFound, Tipo("cobranca-nao-encontrada"));
        }

        using (var pagamento = await PagarAsync(client, pf, id))
        {
            await ApiBank.AssertProblemaAsync(pagamento, HttpStatusCode.Conflict, Tipo("cobranca-direcionada"));
        }

        Assert.Equal("Pendente", (await GetOkAsync(client, pj.Token, $"{Cobrancas}/{id}")).GetProperty("status").GetString());
    }
}
