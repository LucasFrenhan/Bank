using System.Net;
using Npgsql;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Colunas de origem que o código grava em cada fase da troca das chaves estrangeiras de <c>lancamentos</c>
/// (specs/019-modulo-contas, US4; FR-016, FR-017; research R2): transferência, pagamento de fatura, antecipação e
/// liquidação feitos pela API, com os lançamentos lidos direto da tabela.
/// </summary>
public class OrigemLancamentoGravacaoTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Movimentacoes_GravamAOrigemDaFase()
    {
        using var client = factory.CreateClient();

        var pagador = await CriarPfAsync(client);
        var recebedor = await CriarPfAsync(client);
        using (var transferencia = await TransferirAsync(client, pagador, recebedor.Documento, 1m))
        {
            Assert.Equal(HttpStatusCode.Created, transferencia.StatusCode);
        }

        var cartao = await ComFaturaDisponivelAsync(client, 2027);
        using (var pagamento = await PagarFaturaAsync(client, cartao, "2027-03"))
        {
            Assert.Equal(HttpStatusCode.OK, pagamento.StatusCode);
        }

        var (lojista, antecipavel) = await ComRecebivelAsync(client, Brasilia(2027, 6, 1, 10));
        factory.Relogio.Agora = Brasilia(2027, 6, 4, 10);
        using (var antecipacao = await AnteciparAsync(client, lojista, antecipavel.GetProperty("recebivelId").GetGuid()))
        {
            Assert.Equal(HttpStatusCode.OK, antecipacao.StatusCode);
        }

        var (lojistaLiquidacao, liquidavel) = await ComRecebivelAsync(client, Brasilia(2027, 7, 2, 10));
        var dataPrevista = DateOnly.Parse(liquidavel.GetProperty("dataPrevista").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        await factory.ProcessarEmAsync(Brasilia(dataPrevista.Year, dataPrevista.Month, dataPrevista.Day, 0, 0, 0));
        await factory.ProcessarAsync();

        var linhas = await LerAsync([pagador.CarteiraId, recebedor.CarteiraId, cartao.Conta.CarteiraId, lojista.CarteiraId, lojistaLiquidacao.CarteiraId]);
        Assert.Equal(
            ["AntecipacaoRecebivel", "LiquidacaoRecebivel", "PagamentoFatura", "Transferencia", "Transferencia"],
            linhas.Select(l => l.Tipo).Order(StringComparer.Ordinal));
        Assert.All(linhas, AssertGravacaoDaFase);
    }

    /// <summary>Fase 2 (gravar nos dois formatos): origem e coluna antiga preenchidas, com o mesmo identificador.</summary>
    private static void AssertGravacaoDaFase(Linha linha)
    {
        var tipoOrigem = linha.Tipo switch
        {
            "Transferencia" => "Transferencia",
            "PagamentoFatura" => "Fatura",
            _ => "Recebivel",
        };
        Assert.NotNull(linha.ColunaAntiga);
        Assert.Equal((tipoOrigem, linha.ColunaAntiga), (linha.TipoOrigem, linha.OrigemId));
    }

    private async Task<List<Linha>> LerAsync(Guid[] carteiras)
    {
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync(Ct);
        await using var comando = new NpgsqlCommand("""
            SELECT tipo, COALESCE(transferencia_id, fatura_id, recebivel_id), tipo_origem, origem_id
            FROM lancamentos WHERE carteira_id = ANY(@carteiras) AND tipo <> 'Abertura'
            """, conexao);
        comando.Parameters.AddWithValue("carteiras", carteiras);
        await using var leitor = await comando.ExecuteReaderAsync(Ct);
        var linhas = new List<Linha>();
        while (await leitor.ReadAsync(Ct))
        {
            linhas.Add(new Linha(
                leitor.GetString(0),
                leitor.IsDBNull(1) ? null : leitor.GetGuid(1),
                leitor.IsDBNull(2) ? null : leitor.GetString(2),
                leitor.IsDBNull(3) ? null : leitor.GetGuid(3)));
        }

        return linhas;
    }

    private async Task<CartaoTeste> ComFaturaDisponivelAsync(HttpClient client, int ano)
    {
        var pj = await CriarLojistaAsync(factory, client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        factory.Relogio.Agora = Brasilia(ano, 3, 1, 10);
        await ComprarAsync(client, cartao, pj, 10m);
        var liberacao = Bank.SharedKernel.Calendario.CalendarioBancario.ProximoDiaUtil(new DateOnly(ano, 3, 8));
        await factory.ProcessarEmAsync(Brasilia(ano, 3, liberacao.Day, 0, 0, 0));
        return cartao;
    }

    private async Task<(ContaTeste Lojista, System.Text.Json.JsonElement Recebivel)> ComRecebivelAsync(HttpClient client, DateTimeOffset compra)
    {
        var pj = await CriarLojistaAsync(factory, client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        factory.Relogio.Agora = compra;
        var cobranca = await ComprarAsync(client, cartao, pj);
        return (pj, await RecebivelDaCobrancaAsync(client, pj, cobranca));
    }

    /// <summary>Um lançamento que não é de abertura; <c>ColunaAntiga</c> é a coluna de origem anterior à fase 4.</summary>
    private sealed record Linha(string Tipo, Guid? ColunaAntiga, string? TipoOrigem, Guid? OrigemId);
}
