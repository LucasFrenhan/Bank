using System.Data.Common;
using System.Net;
using System.Text.RegularExpressions;
using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// API dos testes de cartão em que a gravação de lançamentos falha (specs/019-modulo-contas, SC-005; research R15): o
/// interceptador recusa o comando que insere em <c>lancamentos</c>, o último participante da unidade de trabalho a
/// gravar. Ele entra em todos os contextos de dados, sem trocar a conexão compartilhada.
/// </summary>
public sealed class FalhaNoLancamentoApiFactory : CartoesApiFactory
{
    public InterceptadorFalhaLancamento Interceptador { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.ConfigureDbContext<MensageriaDbContext>(opcoes => opcoes.AddInterceptors(Interceptador));
            services.ConfigureDbContext<ContasDbContext>(opcoes => opcoes.AddInterceptors(Interceptador));
        });
    }
}

public sealed partial class InterceptadorFalhaLancamento : DbCommandInterceptor
{
    private volatile bool _ativo;

    public bool Ativo
    {
        get => _ativo;
        set => _ativo = value;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Verificar(command);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Verificar(command);
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    private void Verificar(DbCommand command)
    {
        // Tabela com ou sem schema (contas.lancamentos depois da US5); lancamentos_fatura não conta.
        if (_ativo && InsercaoDeLancamento().IsMatch(command.CommandText))
        {
            throw new InvalidOperationException("Falha simulada ao gravar o lançamento.");
        }
    }

    [GeneratedRegex(@"INSERT INTO (\w+\.)?""?lancamentos""? \(")]
    private static partial Regex InsercaoDeLancamento();
}

/// <summary>
/// Atomicidade das operações que movimentam saldo (specs/019-modulo-contas, SC-005, US1 cenário 4; constituição,
/// Princípio IV): uma falha ao gravar o lançamento, depois das demais gravações da operação, não deixa nada no banco.
/// </summary>
public class AtomicidadeMovimentacaoTests(FalhaNoLancamentoApiFactory factory) : IClassFixture<FalhaNoLancamentoApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Interceptador.Ativo = false;
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Transferencia_FalhaNoLancamento_NadaGravado()
    {
        using var client = factory.CreateClient();
        var pagador = await CriarPfAsync(client);
        var recebedor = await CriarPfAsync(client);
        var saldos = (await SaldoAsync(client, pagador), await SaldoAsync(client, recebedor));
        var eventos = await ContarAsync("SELECT count(*) FROM mensageria.outbox_eventos");

        using (await ComFalhaAsync(() => TransferirAsync(client, pagador, recebedor.Documento, 1m), HttpStatusCode.InternalServerError))
        {
        }

        Assert.Equal(saldos, (await SaldoAsync(client, pagador), await SaldoAsync(client, recebedor)));
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM transferencias.transferencias WHERE carteira_origem_id = '{pagador.CarteiraId}'"));
        Assert.Equal(eventos, await ContarAsync("SELECT count(*) FROM mensageria.outbox_eventos"));
        await AssertSemMovimentoAsync(pagador.CarteiraId, recebedor.CarteiraId);
    }

    [Fact]
    public async Task PagamentoDeFatura_FalhaNoLancamento_NadaGravado()
    {
        using var client = factory.CreateClient();
        var pj = await CriarLojistaAsync(factory, client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        factory.Relogio.Agora = Brasilia(2027, 3, 1, 10);
        await ComprarAsync(client, cartao, pj, 10m);
        var liberacao = Bank.SharedKernel.Calendario.CalendarioBancario.ProximoDiaUtil(new DateOnly(2027, 3, 8));
        await factory.ProcessarEmAsync(Brasilia(2027, 3, liberacao.Day, 0, 0, 0));
        var saldo = await SaldoAsync(client, cartao.Conta);
        var limite = await LimiteDisponivelAsync(client, cartao);

        using (await ComFalhaAsync(() => PagarFaturaAsync(client, cartao, "2027-03"), HttpStatusCode.InternalServerError))
        {
        }

        Assert.Equal("Disponivel", (await FaturaAsync(client, cartao, "2027-03")).GetProperty("situacao").GetString());
        Assert.Equal(saldo, await SaldoAsync(client, cartao.Conta));
        Assert.Equal(limite, await LimiteDisponivelAsync(client, cartao));
        await AssertSemMovimentoAsync(cartao.Conta.CarteiraId);
    }

    [Fact]
    public async Task Antecipacao_FalhaNoLancamento_NadaGravado()
    {
        using var client = factory.CreateClient();
        var (lojista, recebivel) = await ComRecebivelAsync(client, Brasilia(2027, 6, 1, 10));
        factory.Relogio.Agora = Brasilia(2027, 6, 4, 10);
        var id = recebivel.GetProperty("recebivelId").GetGuid();

        using (await ComFalhaAsync(() => AnteciparAsync(client, lojista, id), HttpStatusCode.InternalServerError))
        {
        }

        Assert.Equal("Pendente", (await GetOkAsync(client, lojista.Token, $"{Recebiveis}/{id}")).GetProperty("situacao").GetString());
        Assert.Equal(0m, await SaldoAsync(client, lojista));
        await AssertSemMovimentoAsync(lojista.CarteiraId);
    }

    [Fact]
    public async Task Liquidacao_FalhaNoLancamento_NadaGravado()
    {
        using var client = factory.CreateClient();
        var (lojista, recebivel) = await ComRecebivelAsync(client, Brasilia(2027, 7, 2, 10));
        var id = recebivel.GetProperty("recebivelId").GetGuid();
        var dataPrevista = DateOnly.Parse(recebivel.GetProperty("dataPrevista").GetString()!, System.Globalization.CultureInfo.InvariantCulture);

        factory.Interceptador.Ativo = true;
        try
        {
            // O processamento diário registra a falha do item e segue (spec 014); nada do item fica gravado.
            var resumo = await factory.ProcessarEmAsync(Brasilia(dataPrevista.Year, dataPrevista.Month, dataPrevista.Day, 0, 0, 0));
            Assert.Equal(0, resumo.RecebiveisLiquidados);
            Assert.True(resumo.Falhas >= 1, "A liquidação do recebível deveria ter falhado.");
        }
        finally
        {
            factory.Interceptador.Ativo = false;
        }

        Assert.Equal("Pendente", (await GetOkAsync(client, lojista.Token, $"{Recebiveis}/{id}")).GetProperty("situacao").GetString());
        Assert.Equal(0m, await SaldoAsync(client, lojista));
        await AssertSemMovimentoAsync(lojista.CarteiraId);
    }

    private async Task<HttpResponseMessage> ComFalhaAsync(Func<Task<HttpResponseMessage>> operacao, HttpStatusCode esperado)
    {
        factory.Interceptador.Ativo = true;
        try
        {
            var resposta = await operacao();
            Assert.Equal(esperado, resposta.StatusCode);
            return resposta;
        }
        finally
        {
            factory.Interceptador.Ativo = false;
        }
    }

    /// <summary>
    /// Dois créditos simultâneos com uma dívida aberta (specs/027-pagamento-parcial-estorno, FR-020a; T047): a carteira
    /// bloqueada serializa os dois, a dívida é quitada uma vez e o saldo final é exato.
    /// </summary>
    [Fact]
    public async Task DoisCreditosSimultaneos_ComDividaAberta_QuitadaUmaVez()
    {
        using var client = factory.CreateClient();
        var conta = await CriarPfAsync(client);
        var carteira = Bank.Modulos.Contas.Contratos.CarteiraId.De(conta.CarteiraId);
        var saldo = await SaldoAsync(client, conta);
        await MovimentarAsync((contas, ct) => contas.DebitarOuEndividarAsync(Movimento(carteira, saldo + 30m, Bank.Modulos.Contas.Contratos.TipoLancamento.EstornoCompra), ct));

        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => MovimentarAsync(async (contas, ct) =>
        {
            await contas.CreditarAsync(Movimento(carteira, 20m, Bank.Modulos.Contas.Contratos.TipoLancamento.DevolucaoEstorno), ct);
            return 0;
        })));

        Assert.Equal(10m, await SaldoAsync(client, conta));
        Assert.Equal(0L, await ContarAsync($"SELECT count(*) FROM contas.dividas WHERE carteira_id = '{conta.CarteiraId}' AND quitada_em IS NULL"));
        Assert.Equal(2L, await ContarAsync($"SELECT count(*) FROM contas.lancamentos WHERE carteira_id = '{conta.CarteiraId}' AND tipo = 'QuitacaoDivida'"));
        Assert.Equal(0m, await DiferencaSaldoRazaoAsync(factory, conta.CarteiraId));
    }

    private static Bank.Modulos.Contas.Contratos.Movimentacao Movimento(
        Bank.Modulos.Contas.Contratos.CarteiraId carteira, decimal valor, Bank.Modulos.Contas.Contratos.TipoLancamento tipo) =>
        new(carteira, valor, tipo, Bank.Modulos.Contas.Contratos.OrigemId.De(Guid.CreateVersion7()), null, DateTimeOffset.UtcNow);

    private async Task<T> MovimentarAsync<T>(Func<Bank.Modulos.Contas.Contratos.IMovimentacaoContas, CancellationToken, Task<T>> operacao)
    {
        await using var escopo = factory.CriarEscopo();
        var unidade = escopo.ServiceProvider.GetRequiredService<Bank.SharedKernel.Aplicacao.IUnidadeDeTrabalho>();
        await unidade.IniciarAsync(Ct);
        var resultado = await operacao(escopo.ServiceProvider.GetRequiredService<Bank.Modulos.Contas.Contratos.IMovimentacaoContas>(), Ct);
        Assert.True((await unidade.ConfirmarAsync(Ct)).Sucesso);
        return resultado;
    }

    /// <summary>Só a abertura (ou nada) no razão das carteiras, e o saldo coberto pelo razão.</summary>
    private async Task AssertSemMovimentoAsync(params Guid[] carteiras)
    {
        foreach (var carteira in carteiras)
        {
            Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM contas.lancamentos WHERE carteira_id = '{carteira}' AND tipo <> 'Abertura'"));
            Assert.Equal(0m, await DiferencaSaldoRazaoAsync(factory, carteira));
        }
    }

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync(Ct);
        await using var comando = new NpgsqlCommand(sql, conexao);
        return (long)(await comando.ExecuteScalarAsync(Ct))!;
    }

    private async Task<(ContaTeste Lojista, System.Text.Json.JsonElement Recebivel)> ComRecebivelAsync(HttpClient client, DateTimeOffset compra)
    {
        var pj = await CriarLojistaAsync(factory, client);
        var cartao = await CriarPfComCartaoAsync(factory, client);
        factory.Relogio.Agora = compra;
        var cobranca = await ComprarAsync(client, cartao, pj);
        return (pj, await RecebivelDaCobrancaAsync(client, pj, cobranca));
    }
}
