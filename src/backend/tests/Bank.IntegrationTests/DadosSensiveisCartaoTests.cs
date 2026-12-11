using System.Net;
using Bank.Modulos.Cartoes.Application.Processamento;
using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel.Aplicacao;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenTelemetry.Logs;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Número completo e CVV nunca aparecem em banco, logs, spans, métricas, outbox ou erros, e as métricas têm as tags
/// do plano (specs/014-cartao-credito-cobrancas, FR-008, FR-037; SC-009; research R2).
/// </summary>
public class DadosSensiveisCartaoTests(TelemetriaCompletaApiFactory factory) : IClassFixture<TelemetriaCompletaApiFactory>
{
    /// <summary>Colunas de código de 3 dígitos, que podem coincidir com um CVV.</summary>
    private static readonly string[] CodigosDeTresDigitos = ["codigo", "codigo_banco", "codigo_bandeira", "moeda"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NadaVaza_EMetricasSaemComAsTagsDoPlano()
    {
        using var client = factory.CreateClient();
        factory.IniciarCapturaDeMetricas();
        var pj = await CriarPjAsync(client);
        var cartao = await EmitirCartaoAsync(client, await CriarPfAsync(client));
        var corposDeErro = new List<string>();

        var paga = await EmitirAsync(client, pj, 10m);
        var recusada = await EmitirAsync(client, pj, 5000.01m);
        var cancelada = await EmitirAsync(client, pj, 1m);
        await PostOkAsync(client, pj.Token, $"{Cobrancas}/{cancelada}/cancelar");
        (await PagarAsync(client, cartao, paga)).Dispose();
        await GuardarErroAsync(PagarAsync(client, cartao, recusada), HttpStatusCode.UnprocessableEntity);
        await GuardarErroAsync(PagarAsync(client, cartao, paga), HttpStatusCode.Conflict);
        await GuardarErroAsync(PagarAsync(client, cartao, recusada, corpo: cartao.Corpo(validade: "13/99")), HttpStatusCode.BadRequest);
        await GuardarErroAsync(PagarAsync(client, cartao, recusada, corpo: cartao.Corpo(validade: "12/99")), HttpStatusCode.UnprocessableEntity);
        await GuardarErroAsync(PagarAsync(client, cartao, recusada, corpo: new { numeroCartao = cartao.Numero, cvv = int.Parse(cartao.Cvv, System.Globalization.CultureInfo.InvariantCulture) }), HttpStatusCode.BadRequest);
        (await AnteciparAsync(client, pj, (await RecebivelDaCobrancaAsync(client, pj, paga)).GetProperty("recebivelId").GetGuid())).Dispose();

        // Parcelamento e adiantamento (specs/026-parcelamento-compras, T079): opções, compra em 3x e a fatura da
        // última parcela adiantada.
        await GetOkAsync(client, cartao.Conta.Token, $"{Cartoes}/meu/opcoes-parcelamento?valor=300.00");
        var parcelada = await EmitirAsync(client, pj, 300m);
        using (var resposta = await PagarAsync(client, cartao, parcelada, corpo: new
        {
            nomeTitularCartao = "LUCAS SILVA", numeroCartao = cartao.Numero, validade = cartao.Validade, cvv = cartao.Cvv, parcelas = 3,
        }))
        {
            Assert.True(resposta.StatusCode == HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
        }

        await GuardarErroAsync(PagarAsync(client, cartao, recusada, corpo: new
        {
            nomeTitularCartao = "LUCAS SILVA", numeroCartao = cartao.Numero, validade = cartao.Validade, cvv = cartao.Cvv, parcelas = 25,
        }), HttpStatusCode.BadRequest);
        var ultima = (await GetOkAsync(client, cartao.Conta.Token, Faturas)).GetProperty("itens").EnumerateArray()
            .Select(f => f.GetProperty("competencia").GetString()!).Max(StringComparer.Ordinal)!;
        await CreditarAsync(cartao.Conta, 100m); // nesta fábrica a carteira começa sem saldo
        using (var adiantamento = await PagarFaturaAsync(client, cartao, ultima))
        {
            Assert.True(adiantamento.StatusCode == HttpStatusCode.OK, await adiantamento.Content.ReadAsStringAsync(Ct));
        }

        // Respostas de erro, logs e spans.
        Assert.All(corposDeErro, c => Assert.DoesNotContain(cartao.Numero, c, StringComparison.Ordinal));
        var logs = factory.Logs.Copiar();
        Assert.NotEmpty(logs);
        Assert.All(logs, l =>
        {
            Assert.DoesNotContain(cartao.Numero, Texto(l), StringComparison.Ordinal);
            if (l.CategoryName?.StartsWith("Bank.", StringComparison.Ordinal) == true)
            {
                Assert.DoesNotContain(l.Attributes ?? [], a => Equals(a.Value?.ToString(), cartao.Cvv));
            }
        });
        Assert.All(factory.Spans.Copiar(), s => Assert.DoesNotContain(s.TagObjects, t =>
            t.Value?.ToString()?.Contains(cartao.Numero, StringComparison.Ordinal) == true));
        Assert.DoesNotContain(factory.Medicoes, m => m.Tags.Values.Any(v => v == cartao.Numero || v == cartao.Cvv && v is not ("001" or "002")));

        await AssertBancoSemDadosAsync(cartao);

        AssertMetrica("bank.cartoes.emitidos", "bandeira", "001");
        AssertMetrica("bank.cobrancas.emitidas");
        AssertMetrica("bank.cobrancas.canceladas");
        AssertMetrica("bank.cobrancas.autorizacoes", "resultado", "aprovada");
        AssertMetrica("bank.cobrancas.autorizacoes", "resultado", "limite-cartao-insuficiente");
        AssertMetrica("bank.cobrancas.autorizacoes", "resultado", "cartao-nao-autorizado");
        AssertMetrica("bank.recebiveis.antecipados");
        AssertMetrica("bank.faturas.pagamentos", "tipo", "adiantamento");

        async Task GuardarErroAsync(Task<HttpResponseMessage> requisicao, HttpStatusCode status)
        {
            using var resposta = await requisicao;
            Assert.Equal(status, resposta.StatusCode);
            corposDeErro.Add(await resposta.Content.ReadAsStringAsync(Ct));
        }
    }

    /// <summary>
    /// Estorno pedido, enviado e aprovado e pagamento parcial também não vazam o número (specs/027-pagamento-parcial-estorno,
    /// T105). Sem relógio ajustável nesta fábrica, a fatura aberta é liberada por SQL, como no e2e.
    /// </summary>
    [Fact]
    public async Task EstornoEPagamentoParcial_NadaVaza_EMetricasDoPlano()
    {
        using var client = factory.CreateClient();
        factory.IniciarCapturaDeMetricas();
        var pj = await CriarPjAsync(client);
        var cartao = await EmitirCartaoAsync(client, await CriarPfAsync(client));
        await ComprarAsync(client, cartao, pj, 100m);
        var estornada = await ComprarAsync(client, cartao, pj, 40m);
        factory.Bandeira.ConfirmarTodas();

        using (var pedido = await PostAsync(client, pj.Token, $"{Cobrancas}/{estornada}/estorno", chave: Guid.NewGuid()))
        {
            Assert.True(pedido.StatusCode == HttpStatusCode.Accepted, await pedido.Content.ReadAsStringAsync(Ct));
        }

        await EntregarPedidosDeEstornoAsync();
        var naBandeira = factory.Bandeira.Estornos().Single(e => e.Situacao == "pendente" && factory.Bandeira.Autorizacoes()
            .Any(a => a.Id == e.AutorizacaoId && a.CartaoId == factory.Bandeira.CartaoPorNumero(cartao.Numero)!.Id));
        factory.Bandeira.Decidir(naBandeira.Id, aprovado: true);
        await ActivatorUtilities.CreateInstance<Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna.AvisosEstornoHospedado>(factory.Services).RodadaAsync(50, Ct);
        Assert.Equal("Aprovado", (await GetOkAsync(client, pj.Token, $"{Cobrancas}/{estornada}")).GetProperty("estorno").GetProperty("estado").GetString());

        var competencia = await LiberarFaturaAbertaAsync(cartao);
        await CreditarAsync(cartao.Conta, 100m);
        await GetOkAsync(client, cartao.Conta.Token, $"{Faturas}/{competencia}/simulacao-pagamento?valor=30");
        using (var parcial = await PostAsync(client, cartao.Conta.Token, $"{Faturas}/{competencia}/pagar", new { valor = 30m }, Guid.NewGuid()))
        {
            Assert.True(parcial.StatusCode == HttpStatusCode.OK, await parcial.Content.ReadAsStringAsync(Ct));
        }

        Assert.All(factory.Logs.Copiar(), l => Assert.DoesNotContain(cartao.Numero, Texto(l), StringComparison.Ordinal));
        Assert.All(factory.Spans.Copiar(), s => Assert.DoesNotContain(s.TagObjects, t =>
            t.Value?.ToString()?.Contains(cartao.Numero, StringComparison.Ordinal) == true));
        Assert.DoesNotContain(factory.Medicoes, m => m.Tags.Values.Any(v => v == cartao.Numero));
        await AssertBancoSemDadosAsync(cartao);

        AssertMetrica("bank.cartoes.estornos", "resultado", "solicitado");
        AssertMetrica("bank.cartoes.estornos", "resultado", "aprovado");
        AssertMetrica("bank.faturas.pagamentos", "tipo", "parcial");
    }

    /// <summary>Consumidor de <c>cartoes.estorno-solicitado</c>, chamado direto como o Worker faria.</summary>
    private async Task EntregarPedidosDeEstornoAsync()
    {
        await using var contexto = factory.CriarContexto();
        var eventos = await contexto.EventosOutbox.AsNoTracking().Where(e => e.Tipo == "cartoes.estorno-solicitado").ToListAsync(Ct);
        foreach (var evento in eventos.Select(e => System.Text.Json.JsonDocument.Parse(e.Payload).RootElement))
        {
            await using var escopo = factory.CriarEscopo();
            var unidade = escopo.ServiceProvider.GetRequiredService<Bank.Modulos.Cartoes.Application.Abstracoes.IUnidadeDeCartoes>();
            await unidade.IniciarAsync(Ct);
            var estornoId = Bank.Modulos.Cartoes.Domain.EstornoId.De(evento.GetProperty("estornoId").GetGuid());
            await ActivatorUtilities.CreateInstance<Bank.Modulos.Cartoes.Application.BandeiraExterna.AvisosBandeira>(escopo.ServiceProvider).SolicitarEstornoAsync(
                new Bank.Modulos.Cartoes.Application.BandeiraExterna.EstornoSolicitadoNoBank(
                    estornoId, Bank.Modulos.Cartoes.Domain.AutorizacaoBandeiraId.De(evento.GetProperty("autorizacaoBandeiraId").GetGuid())),
                Ct);
            await unidade.ConfirmarAsync(Ct);
        }
    }

    /// <summary>Antedata a fatura aberta mais antiga do cartão e a libera, como o e2e (specs/015, research R13).</summary>
    private async Task<string> LiberarFaturaAbertaAsync(CartaoTeste cartao)
    {
        const string hoje = "(now() AT TIME ZONE 'America/Sao_Paulo')::date";
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync(Ct);
        await using var comando = new NpgsqlCommand($"""
            UPDATE cartoes.faturas SET
              competencia = (date_trunc('month', {hoje}) - interval '1 month')::date,
              inicio = {hoje} - 35, fechamento = {hoje} - 4, vencimento = {hoje} + 5, liberada_em = now()
            WHERE id = (
              SELECT f.id FROM cartoes.faturas f JOIN cartoes.cartoes c ON c.id = f.cartao_id
              WHERE c.usuario_id = @usuario AND f.liberada_em IS NULL AND f.paga_em IS NULL ORDER BY f.competencia LIMIT 1)
            RETURNING to_char(competencia, 'YYYY-MM')
            """, conexao);
        comando.Parameters.AddWithValue("usuario", cartao.Conta.UsuarioId);
        return (string)(await comando.ExecuteScalarAsync(Ct))!;
    }

    private async Task CreditarAsync(ContaTeste conta, decimal valor)
    {
        await using var escopo = factory.CriarEscopo();
        var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>();
        await unidade.IniciarAsync(Ct);
        await escopo.ServiceProvider.GetRequiredService<IMovimentacaoContas>().CreditarAsync(
            new Movimentacao(CarteiraId.De(conta.CarteiraId), valor, TipoLancamento.Transferencia, OrigemId.De(Guid.CreateVersion7()), "Teste", DateTimeOffset.UtcNow), Ct);
        Assert.True((await unidade.ConfirmarAsync(Ct)).Sucesso);
    }

    /// <summary>Procura o número em todas as colunas de todas as tabelas e o CVV como valor exato de colunas de texto.</summary>
    private async Task AssertBancoSemDadosAsync(CartaoTeste cartao)
    {
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync(Ct);
        var colunas = new List<(string Schema, string Tabela, string Coluna, bool Texto)>();
        await using (var comando = new NpgsqlCommand("SELECT table_schema, table_name, column_name, data_type IN ('text', 'character varying', 'character') FROM information_schema.columns WHERE table_schema IN ('public', 'cartoes')", conexao))
        await using (var leitor = await comando.ExecuteReaderAsync(Ct))
        {
            while (await leitor.ReadAsync(Ct))
            {
                colunas.Add((leitor.GetString(0), leitor.GetString(1), leitor.GetString(2), leitor.GetBoolean(3)));
            }
        }

        Assert.Contains(colunas, c => c is { Schema: "cartoes", Tabela: "cartoes", Coluna: "impressao_digital" }); // schema cartoes (specs/021-modulo-cartoes, R17)
        foreach (var (schema, tabela, coluna, texto) in colunas)
        {
            await using var comando = new NpgsqlCommand(
                $"SELECT count(*) FROM \"{schema}\".\"{tabela}\" WHERE \"{coluna}\"::text LIKE '%' || @numero || '%'" +
                (texto && !CodigosDeTresDigitos.Contains(coluna) ? $" OR \"{coluna}\"::text = @cvv" : string.Empty), conexao);
            comando.Parameters.AddWithValue("numero", cartao.Numero);
            comando.Parameters.AddWithValue("cvv", cartao.Cvv);
            Assert.True((long)(await comando.ExecuteScalarAsync(Ct))! == 0, $"Dado de cartão em {tabela}.{coluna}");
        }
    }

    private static string Texto(LogRecord log) =>
        string.Join(' ', [log.FormattedMessage ?? string.Empty, log.Exception?.ToString() ?? string.Empty, .. (log.Attributes ?? []).Select(a => a.Value?.ToString() ?? string.Empty)]);

    private void AssertMetrica(string nome, string? tag = null, string? valor = null) =>
        Assert.Contains(factory.Medicoes, m => m.Nome == nome && (tag is null || m.Tags.GetValueOrDefault(tag) == valor));
}
