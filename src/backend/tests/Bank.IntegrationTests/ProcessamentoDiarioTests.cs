using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Application.Processamento;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.Modulos.Cobrancas.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Lançamento e liberação de faturas (specs/014-cartao-credito-cobrancas, US4; FR-022 a FR-026; SC-005, SC-006). Cada
/// teste usa um ano próprio, porque a fábrica é compartilhada.
/// </summary>
public class ProcessamentoDiarioTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    /// <summary>Desde a spec 026 (research R1) a compra é lançada na aprovação; a rotina não lança de novo.</summary>
    [Fact]
    public async Task CompraDeHoje_LancadaNaAprovacao_ERotinaNaoRepete()
    {
        using var client = factory.CreateClient();
        var (pj, cartao) = await ContasAsync(client);
        factory.Relogio.Agora = Brasilia(2027, 11, 24, 10); // quarta-feira
        await ComprarAsync(client, cartao, pj);

        var hoje = await FaturaAsync(client, cartao, "2027-12");
        Assert.Equal(("Aberta", 299.90m), (hoje.GetProperty("situacao").GetString(), hoje.GetProperty("total").GetDecimal()));
        var item = Assert.Single(hoje.GetProperty("lancamentos").EnumerateArray());
        Assert.Equal(("Empresa Exemplo Ltda", "Café Especial", 299.90m, "2027-11-24"),
            (item.GetProperty("estabelecimento").GetString(), item.GetProperty("descricao").GetString(), item.GetProperty("valor").GetDecimal(), item.GetProperty("dataCompra").GetString()));
        Assert.Equal(0m, (await GetOkAsync(client, cartao.Conta.Token, MeuCartao)).GetProperty("comprasALancar").GetDecimal());
        Assert.Equal(4700.10m, await LimiteDisponivelAsync(client, cartao));

        await factory.ProcessarEmAsync(Brasilia(2027, 11, 25, 0, 0, 0));

        var depois = await FaturaAsync(client, cartao, "2027-12");
        Assert.Equal(("Aberta", 299.90m, 1), (depois.GetProperty("situacao").GetString(), depois.GetProperty("total").GetDecimal(), depois.GetProperty("lancamentos").GetArrayLength()));
        Assert.Equal(4700.10m, await LimiteDisponivelAsync(client, cartao));
    }

    [Fact]
    public async Task ViradaDoDia07_DefineOCicloELiberaSoDepoisDeLancar()
    {
        using var client = factory.CreateClient();
        var (pj, cartao) = await ContasAsync(client);
        factory.Relogio.Agora = Brasilia(2026, 12, 7, 23, 59, 59); // segunda-feira
        await ComprarAsync(client, cartao, pj, 100m);
        factory.Relogio.Agora = Brasilia(2026, 12, 8, 0, 0, 0);
        await ComprarAsync(client, cartao, pj, 50m);

        var fechada = await FaturaAsync(client, cartao, "2026-12");
        Assert.Equal("Fechada", fechada.GetProperty("situacao").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, fechada.GetProperty("valorAPagar").ValueKind);

        await factory.ProcessarAsync();

        var dezembro = await FaturaAsync(client, cartao, "2026-12");
        Assert.Equal(("Disponivel", 100m, 100m, "2026-12-10", "2026-12-07", "2026-11-08"),
            (dezembro.GetProperty("situacao").GetString(), dezembro.GetProperty("total").GetDecimal(), dezembro.GetProperty("valorAPagar").GetDecimal(),
             dezembro.GetProperty("vencimento").GetString(), dezembro.GetProperty("fechamento").GetString(), dezembro.GetProperty("inicio").GetString()));

        await factory.ProcessarEmAsync(Brasilia(2026, 12, 9, 0, 0, 0));
        var janeiro = await FaturaAsync(client, cartao, "2027-01");
        Assert.Equal(("Aberta", 50m, "2027-01-11"), (janeiro.GetProperty("situacao").GetString(), janeiro.GetProperty("total").GetDecimal(), janeiro.GetProperty("vencimento").GetString()));
    }

    [Fact]
    public async Task DiasNaoUteis_NadaELancado_SextaVaiParaSegunda()
    {
        using var client = factory.CreateClient();
        var (pj, cartao) = await ContasAsync(client);
        factory.Relogio.Agora = Brasilia(2027, 5, 7, 18); // sexta-feira
        await ComprarAsync(client, cartao, pj, 100m);

        Assert.Equal(ResumoRodada.Vazio, await factory.ProcessarEmAsync(Brasilia(2027, 5, 8, 0, 0, 0)));
        Assert.Equal(ResumoRodada.Vazio, await factory.ProcessarEmAsync(Brasilia(2027, 5, 9, 12)));
        Assert.Equal(("Fechada", 100m), Resumo(await FaturaAsync(client, cartao, "2027-05"))); // lançada na aprovação (spec 026)

        await factory.ProcessarEmAsync(Brasilia(2027, 5, 10, 0, 0, 0));

        var liberada = await FaturaAsync(client, cartao, "2027-05");
        Assert.Equal(("Disponivel", 100m), Resumo(liberada));
        Assert.Equal("2027-05-10", liberada.GetProperty("vencimento").GetString());
    }

    [Fact]
    public async Task CompraNoDomingoDia07_EntraNaFaturaDoMes()
    {
        using var client = factory.CreateClient();
        var (pj, cartao) = await ContasAsync(client);
        factory.Relogio.Agora = Brasilia(2027, 3, 7, 20); // domingo
        await ComprarAsync(client, cartao, pj, 100m);

        await factory.ProcessarEmAsync(Brasilia(2027, 3, 8, 0, 0, 0));

        Assert.Equal(("Disponivel", 100m), Resumo(await FaturaAsync(client, cartao, "2027-03")));
    }

    [Fact]
    public async Task Feriado_NadaELancado()
    {
        using var client = factory.CreateClient();
        var (pj, cartao) = await ContasAsync(client);
        factory.Relogio.Agora = Brasilia(2028, 4, 20, 10); // quinta-feira, véspera de Tiradentes
        await ComprarAsync(client, cartao, pj, 100m);

        Assert.Equal(ResumoRodada.Vazio, await factory.ProcessarEmAsync(Brasilia(2028, 4, 21, 12)));
        await factory.ProcessarEmAsync(Brasilia(2028, 4, 24, 0, 0, 0));

        Assert.Equal(100m, (await FaturaAsync(client, cartao, "2028-05")).GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task RepetidoEAtrasado_CadaCompraUmaVez_NoCicloCerto()
    {
        using var client = factory.CreateClient();
        var (pj, cartao) = await ContasAsync(client);
        foreach (var dia in new[] { 1, 5, 7 })
        {
            factory.Relogio.Agora = Brasilia(2029, 2, dia, 10);
            await ComprarAsync(client, cartao, pj, 10m);
        }

        factory.Relogio.Agora = Brasilia(2029, 2, 8, 10);
        await ComprarAsync(client, cartao, pj, 1m);

        // Parado por dias: só volta em 20/02 (terça-feira), depois do vencimento (12/02).
        await factory.ProcessarEmAsync(Brasilia(2029, 2, 20, 9));
        await factory.ProcessarAsync();
        await factory.ProcessarEmAsync(Brasilia(2029, 2, 21, 9));

        var fevereiro = await FaturaAsync(client, cartao, "2029-02");
        Assert.Equal(30m, fevereiro.GetProperty("total").GetDecimal());
        Assert.Equal(3, fevereiro.GetProperty("lancamentos").GetArrayLength());
        Assert.Equal("2029-02-20", fevereiro.GetProperty("vencimento").GetString()); // vence no dia da liberação
        Assert.Equal((1, 0.15m), (fevereiro.GetProperty("diasAtraso").GetInt32(), fevereiro.GetProperty("juros").GetDecimal()));
        Assert.Equal(("Aberta", 1m), Resumo(await FaturaAsync(client, cartao, "2029-03")));
        await AssertCadaCompraLancadaUmaVezAsync();
    }

    [Fact]
    public async Task LiberadaComAtraso_NoDiaDaLiberacao_SemJurosNemBloqueio()
    {
        using var client = factory.CreateClient();
        var (pj, cartao) = await ContasAsync(client);
        factory.Relogio.Agora = Brasilia(2030, 2, 1, 10);
        await ComprarAsync(client, cartao, pj, 100m);

        await factory.ProcessarEmAsync(Brasilia(2030, 2, 20, 9));

        var fatura = await FaturaAsync(client, cartao, "2030-02");
        Assert.Equal(("Disponivel", 0m, 100m), (fatura.GetProperty("situacao").GetString(), fatura.GetProperty("juros").GetDecimal(), fatura.GetProperty("valorAPagar").GetDecimal()));
        await ComprarAsync(client, cartao, pj, 1m);
    }

    [Fact]
    public async Task ExecucoesSimultaneas_NaoDuplicam()
    {
        using var client = factory.CreateClient();
        var pj = await CriarLojistaAsync(factory, client);
        var cartoes = new List<CartaoTeste>();
        for (var i = 0; i < 5; i++)
        {
            cartoes.Add(await CriarPfComCartaoAsync(factory, client));
        }

        factory.Relogio.Agora = Brasilia(2031, 2, 3, 10);
        foreach (var cartao in cartoes)
        {
            await ComprarAsync(client, cartao, pj, 10m);
            await ComprarAsync(client, cartao, pj, 5m);
        }

        factory.Relogio.Agora = Brasilia(2031, 2, 4, 0, 0, 0);
        var resumos = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => factory.ProcessarAsync()));

        Assert.All(resumos, r => Assert.Equal(0, r.Falhas));
        foreach (var cartao in cartoes)
        {
            Assert.Equal(15m, (await FaturaAsync(client, cartao, "2031-02")).GetProperty("total").GetDecimal());
        }

        await AssertCadaCompraLancadaUmaVezAsync();
    }

    [Fact]
    public async Task CompraNaoConfirmada_SeguraOCartao_EEntraNaFatura()
    {
        using var client = factory.CreateClient();
        var (pj, cartao) = await ContasAsync(client);
        factory.Relogio.Agora = Brasilia(2028, 9, 7, 23, 59, 0); // quinta-feira (feriado; o dia 8 é útil)
        await ComprarAsync(client, cartao, pj, 100m);
        var cobranca = await EmitirAsync(client, pj, 50m);

        // Segura a gravação do pagamento das 23:59:59 com um bloqueio na tabela de recebíveis.
        await using var conexao = new NpgsqlConnection(factory.ConnectionString);
        await conexao.OpenAsync(Ct);
        await using var trava = await conexao.BeginTransactionAsync(Ct);
        await using (var comando = new NpgsqlCommand("LOCK TABLE cobrancas.recebiveis IN SHARE ROW EXCLUSIVE MODE", conexao, trava))
        {
            await comando.ExecuteNonQueryAsync(Ct);
        }

        factory.Relogio.Agora = Brasilia(2028, 9, 7, 23, 59, 59);
        var pagamento = PagarAsync(client, cartao, cobranca);
        await AguardarBloqueioAsync(conexao, trava);

        factory.Relogio.Agora = Brasilia(2028, 9, 8, 0, 0, 0);
        var processamento = factory.ProcessarAsync();
        await Task.Delay(300, Ct);
        Assert.False(processamento.IsCompleted, "O processamento deveria esperar o cartão bloqueado.");

        await trava.CommitAsync(Ct);
        using var resposta = await pagamento;
        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        await processamento;

        Assert.Equal(("Disponivel", 150m), Resumo(await FaturaAsync(client, cartao, "2028-09")));
    }

    [Fact]
    public async Task FalhaEmUmCartao_NaoParaOsDemais_ELiberadaDepois()
    {
        using var client = factory.CreateClient();
        var (pj, comFalha) = await ContasAsync(client);
        var (_, semFalha) = await ContasAsync(client);
        factory.Relogio.Agora = Brasilia(2027, 8, 6, 10); // sexta-feira
        await ComprarAsync(client, comFalha, pj, 10m, "FALHAR");
        await ComprarAsync(client, semFalha, pj, 20m);
        await using var contexto = factory.CriarContexto();
        await contexto.Database.ExecuteSqlRawAsync(
            """
            CREATE FUNCTION falhar_liberacao_de_teste() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'falha de teste'; END; $$;
            CREATE TRIGGER tg_falha_de_teste BEFORE UPDATE ON cartoes.faturas FOR EACH ROW WHEN (NEW.total = 10 AND NEW.liberada_em IS NOT NULL) EXECUTE FUNCTION falhar_liberacao_de_teste();
            """, Ct);

        try
        {
            var resumo = await factory.ProcessarEmAsync(Brasilia(2027, 8, 9, 0, 0, 0));

            Assert.True(resumo.Falhas >= 1);
            Assert.Equal(("Fechada", 10m), Resumo(await FaturaAsync(client, comFalha, "2027-08")));
            Assert.Equal(("Disponivel", 20m), Resumo(await FaturaAsync(client, semFalha, "2027-08")));
        }
        finally
        {
            await contexto.Database.ExecuteSqlRawAsync("DROP TRIGGER tg_falha_de_teste ON cartoes.faturas; DROP FUNCTION falhar_liberacao_de_teste();", Ct);
        }

        Assert.Equal(0, (await factory.ProcessarAsync()).Falhas);
        Assert.Equal(("Disponivel", 10m), Resumo(await FaturaAsync(client, comFalha, "2027-08")));
    }

    /// <summary>
    /// Sem o consumo de Notificações (esta fábrica não tem Worker), a rotina conclui igual: a fatura é liberada e os
    /// eventos ficam no outbox (specs/028-notificacoes-clientes, SC-005; T041).
    /// </summary>
    [Fact]
    public async Task SemConsumoDeNotificacoes_RotinaConcluiIgual_EventosNoOutbox()
    {
        using var client = factory.CreateClient();
        var (pj, cartao) = await ContasAsync(client);
        factory.Relogio.Agora = Brasilia(2031, 12, 2, 10);
        await ComprarAsync(client, cartao, pj, 70m);

        await factory.ProcessarEmAsync(Brasilia(2031, 12, 8, 9));

        Assert.Equal(("Disponivel", 70m), Resumo(await FaturaAsync(client, cartao, "2031-12")));
        Assert.Equal(1, await EventosDoTitularAsync(factory, "cartoes.fatura-liberada", cartao.Conta.UsuarioId));
        Assert.Equal(1, await EventosDoTitularAsync(factory, "cartoes.lembrete-vencimento-gerado", cartao.Conta.UsuarioId)); // vence em 10/12
    }

    /// <summary>Eventos de fatura do titular no outbox (specs/028-notificacoes-clientes).</summary>
    internal static async Task<int> EventosDoTitularAsync(BankApiFactory api, string tipo, Guid titular)
    {
        await using var contexto = api.CriarContexto();
        return contexto.EventosOutbox.AsNoTracking().AsEnumerable()
            .Count(e => e.Tipo == tipo && e.Payload.Contains(titular.ToString(), StringComparison.Ordinal));
    }

    private async Task<(ContaTeste Lojista, CartaoTeste Cartao)> ContasAsync(HttpClient client) =>
        (await CriarLojistaAsync(factory, client), await CriarPfComCartaoAsync(factory, client));

    private static (string? Situacao, decimal Total) Resumo(System.Text.Json.JsonElement fatura) =>
        (fatura.GetProperty("situacao").GetString(), fatura.GetProperty("total").GetDecimal());

    private static async Task AguardarBloqueioAsync(NpgsqlConnection conexao, NpgsqlTransaction transacao)
    {
        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
        {
            await using var comando = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE NOT granted AND relation = 'cobrancas.recebiveis'::regclass", conexao, transacao);
            return (long)(await comando.ExecuteScalarAsync(Ct))! > 0;
        }), "O pagamento não chegou à gravação.");
    }

    /// <summary>Compras de faturas liberadas lançadas exatamente uma vez, na própria fatura, e totais coerentes (SC-005, SC-006).</summary>
    private async Task AssertCadaCompraLancadaUmaVezAsync()
    {
        await using var contexto = factory.CriarContextoCartoes();
        Assert.Equal(0, await contexto.ComprasCartao.CountAsync(
            c => contexto.Faturas.Any(f => f.Id == c.FaturaId && f.LiberadaEm != null) && contexto.LancamentosFatura.Count(l => l.CompraId == c.Id && l.FaturaId == c.FaturaId) != 1, Ct));
        Assert.Equal(0, await contexto.Faturas.CountAsync(
            f => f.Total != (contexto.LancamentosFatura.Where(l => l.FaturaId == f.Id).Sum(l => (decimal?)l.Valor) ?? 0m), Ct));
    }
}

/// <summary>Serviço hospedado do Worker (specs/014-cartao-credito-cobrancas, FR-022; research R7, R17).</summary>
public class ProcessamentoHospedadoTests(AmbienteProcessamento ambiente) : IClassFixture<AmbienteProcessamento>
{
    [Fact]
    public async Task Ligado_LiberaNaPartida()
    {
        using var client = ambiente.Api.CreateClient();
        var pj = await CriarLojistaAsync(ambiente.Api, client);
        var cartao = await CriarPfComCartaoAsync(ambiente.Api, client);
        ambiente.Api.Relogio.Agora = Brasilia(2027, 12, 6, 10); // segunda-feira
        await ComprarAsync(client, cartao, pj, 10m);

        ambiente.Api.Relogio.Agora = Brasilia(2027, 12, 8, 0, 0, 1);
        ambiente.IniciarWorker();

        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
            (await FaturaAsync(client, cartao, "2027-12")).GetProperty("situacao").GetString() == "Disponivel"), "A fatura não foi liberada pelo Worker.");

        // Segunda rodada, pelo intervalo.
        await ComprarAsync(client, cartao, pj, 5m);
        ambiente.Api.Relogio.Agora = Brasilia(2028, 1, 10, 0, 0, 1); // segunda-feira
        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
            (await FaturaAsync(client, cartao, "2028-01")).GetProperty("situacao").GetString() == "Disponivel"), "A segunda rodada não liberou a fatura.");

        Assert.Contains(ambiente.Worker.Spans.Copiar(), s => s.OperationName == ProcessarRecebiveisDoDia.NomeSpan);
        // A rodada registra a execução depois das etapas que seguem a liberação (lembrete e inadimplência; spec 028).
        Assert.True(await BankWorkerFactory.AguardarAsync(() => ambiente.Worker.Somar("bank.processamento.execucoes", "resultado", "concluida") >= 2),
            "A segunda rodada não terminou.");
        Assert.Equal(0, ambiente.Worker.Somar("bank.processamento.compras_lancadas")); // lançadas na aprovação (spec 026)
        Assert.Equal(2, ambiente.Worker.Somar("bank.processamento.faturas_liberadas"));
        Assert.True(ambiente.Worker.Somar("bank.processamento.duracao") >= 0);
    }
}

/// <summary>API com relógio ajustável e Worker com o processamento ligado, no mesmo relógio.</summary>
public sealed class AmbienteProcessamento : IAsyncLifetime
{
    private BankWorkerFactory? _worker;
    private BrokerDeTeste? _broker;

    public CartoesApiFactory Api { get; } = new();

    public BankWorkerFactory Worker => _worker ?? throw new InvalidOperationException("O Worker não foi iniciado.");

    public async ValueTask InitializeAsync()
    {
        await Api.InitializeAsync();
        _ = Api.Server;
        _broker = await RabbitMqCompartilhado.CriarVirtualHostAsync();
    }

    public void IniciarWorker()
    {
        _worker = new BankWorkerFactory(Api.ConnectionString, _broker!, servicos =>
        {
            servicos.AddSingleton<TimeProvider>(Api.Relogio);
            servicos.PostConfigure<Bank.SharedKernel.Infrastructure.Hospedagem.RotinaDiariaOptions>(o =>
            {
                o.Habilitado = true;
                o.IntervaloSegundos = 1;
            });
        });
        _worker.Iniciar();
    }

    public async ValueTask DisposeAsync()
    {
        if (_worker is not null)
        {
            await _worker.DisposeAsync();
        }

        await Api.DisposeAsync();
    }
}

/// <summary>
/// Notificações de fatura fechada e de vencimento próximo, da rotina diária à caixa do titular (specs/028-notificacoes-clientes,
/// US4; FR-009 a FR-011; T041): a API roda a rotina num relógio ajustável e o Worker, no mesmo relógio, consome os eventos.
/// Cada teste usa um mês próprio.
/// </summary>
public class NotificacoesFaturaTests(AmbienteNotificacoesFatura ambiente) : IClassFixture<AmbienteNotificacoesFatura>
{
    private static readonly TimeSpan UmMinuto = TimeSpan.FromMinutes(1);

    private CartoesApiFactory Api => ambiente.Api;

    [Fact]
    public async Task LiberadaJaNaJanela_FaturaFechadaEAVencer_ParaOTitular()
    {
        using var client = Api.CreateClient();
        Api.Relogio.Agora = Brasilia(2032, 12, 1, 10); // o cartão nasce no mês do teste
        var pj = await CriarLojistaAsync(Api, client);
        var cartao = await CriarPfComCartaoAsync(Api, client);
        await ComprarAsync(client, cartao, pj, 1234.56m);

        await Api.ProcessarEmAsync(Brasilia(2032, 12, 8, 9)); // vence em 10/12: faltam 2 dias

        var itens = await AguardarNotificacoesAsync(client, cartao, 2);
        var final = cartao.Numero[^4..];
        var fechada = itens.Single(i => i.GetProperty("tipo").GetString() == "FaturaFechada");
        Assert.Equal(
            ("Fatura fechada", $"A fatura de dezembro do cartão final {final} fechou em R$ 1.234,56, com vencimento em 10/12/2032.", "fatura"),
            (fechada.GetProperty("titulo").GetString(), fechada.GetProperty("mensagem").GetString(), fechada.GetProperty("recurso").GetProperty("tipo").GetString()));
        var aVencer = itens.Single(i => i.GetProperty("tipo").GetString() == "FaturaAVencer");
        Assert.Equal($"A fatura do cartão final {final}, de R$ 1.234,56, vence em 10/12/2032.", aVencer.GetProperty("mensagem").GetString());
        Assert.Equal(fechada.GetProperty("recurso").GetProperty("id").GetGuid(), aVencer.GetProperty("recurso").GetProperty("id").GetGuid());
        foreach (var item in itens)
        {
            Assert.DoesNotContain(cartao.Numero, item.GetProperty("mensagem").GetString(), StringComparison.Ordinal);
        }
    }

    /// <summary>Julho/2032: 10/07 é sábado, vence em 12/07; liberada em 08/07 faltam 4 dias, em 09/07 faltam 3.</summary>
    [Fact]
    public async Task TresDiasAntes_UmLembreteSo_MesmoComRotinaRepetida()
    {
        using var client = Api.CreateClient();
        Api.Relogio.Agora = Brasilia(2032, 7, 1, 10);
        var pj = await CriarLojistaAsync(Api, client);
        var cartao = await CriarPfComCartaoAsync(Api, client);
        await ComprarAsync(client, cartao, pj, 50m);

        await Api.ProcessarEmAsync(Brasilia(2032, 7, 8, 9));
        Assert.Equal("FaturaFechada", (await AguardarNotificacoesAsync(client, cartao, 1))[0].GetProperty("tipo").GetString());
        Assert.Equal(0, await ProcessamentoDiarioTests.EventosDoTitularAsync(Api, "cartoes.lembrete-vencimento-gerado", cartao.Conta.UsuarioId));

        await Api.ProcessarEmAsync(Brasilia(2032, 7, 9, 9));
        await Api.ProcessarEmAsync(Brasilia(2032, 7, 9, 15));
        await Api.ProcessarEmAsync(Brasilia(2032, 7, 12, 9)); // dia do vencimento: já avisado

        var itens = await AguardarNotificacoesAsync(client, cartao, 2);
        Assert.Equal("A fatura do cartão final " + cartao.Numero[^4..] + ", de R$ 50,00, vence em 12/07/2032.",
            itens.Single(i => i.GetProperty("tipo").GetString() == "FaturaAVencer").GetProperty("mensagem").GetString());
        Assert.Equal(1, await ProcessamentoDiarioTests.EventosDoTitularAsync(Api, "cartoes.lembrete-vencimento-gerado", cartao.Conta.UsuarioId));
    }

    /// <summary>
    /// Setembro/2033: vence em 12/09 (10/09 é sábado). Paga no dia da liberação, antes da janela: sem lembrete. Dezembro/2033:
    /// paga antes do fechamento (adiantada), não é liberada: sem fatura fechada.
    /// </summary>
    [Fact]
    public async Task PagaAntesDaJanelaOuAdiantada_SemNotificacaoDaquelaFatura()
    {
        using var client = Api.CreateClient();
        Api.Relogio.Agora = Brasilia(2033, 9, 1, 10);
        var pj = await CriarLojistaAsync(Api, client);
        var paga = await CriarPfComCartaoAsync(Api, client);
        var adiantada = await CriarPfComCartaoAsync(Api, client);
        var testemunha = await CriarPfComCartaoAsync(Api, client);

        await ComprarAsync(client, paga, pj, 20m);
        await Api.ProcessarEmAsync(Brasilia(2033, 9, 8, 9));
        // Conferida ainda em setembro: em dezembro, ela já estaria fora dos 90 dias da caixa (FR-022).
        Assert.Equal(["FaturaFechada"], (await AguardarNotificacoesAsync(client, paga, 1)).Select(i => i.GetProperty("tipo").GetString()));
        Api.Relogio.Agora = Brasilia(2033, 9, 8, 10);
        using (var pagamento = await PagarFaturaAsync(client, paga, "2033-09"))
        {
            Assert.True(pagamento.IsSuccessStatusCode, await pagamento.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        await Api.ProcessarEmAsync(Brasilia(2033, 9, 9, 9));
        Assert.Equal(0, await ProcessamentoDiarioTests.EventosDoTitularAsync(Api, "cartoes.lembrete-vencimento-gerado", paga.Conta.UsuarioId));

        Api.Relogio.Agora = Brasilia(2033, 12, 1, 10);
        await ComprarAsync(client, adiantada, pj, 30m);
        await ComprarAsync(client, testemunha, pj, 40m);
        using (var pagamento = await PagarFaturaAsync(client, adiantada, "2033-12"))
        {
            Assert.True(pagamento.IsSuccessStatusCode, await pagamento.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        await Api.ProcessarEmAsync(Brasilia(2033, 12, 8, 9)); // vence em 12/12: faltam 4 dias

        // A notificação da testemunha prova que o consumo andou; a da adiantada não existe.
        await AguardarNotificacoesAsync(client, testemunha, 1);
        Assert.Equal(0, await ProcessamentoDiarioTests.EventosDoTitularAsync(Api, "cartoes.fatura-liberada", adiantada.Conta.UsuarioId));
        Assert.Equal(0, (await GetOkAsync(client, adiantada.Conta.Token, ApiNotificacoes.Notificacoes)).GetProperty("totalItens").GetInt32());
    }

    private async Task<List<System.Text.Json.JsonElement>> AguardarNotificacoesAsync(HttpClient client, CartaoTeste cartao, int quantidade)
    {
        List<System.Text.Json.JsonElement> itens = [];
        var chegaram = await BankWorkerFactory.AguardarAsync(async () =>
        {
            itens = [.. (await GetOkAsync(client, cartao.Conta.Token, ApiNotificacoes.Notificacoes)).GetProperty("itens").EnumerateArray()];
            return itens.Count >= quantidade;
        }, UmMinuto);
        Assert.True(chegaram, $"Esperava {quantidade} notificação(ões) do titular; vieram {itens.Count}. {await DiagnosticoAsync(cartao)}");
        Assert.Equal(quantidade, itens.Count);
        return itens;
    }

    /// <summary>O que o banco tem do titular quando a notificação não chega: notificações e eventos de fatura no outbox.</summary>
    private async Task<string> DiagnosticoAsync(CartaoTeste cartao)
    {
        var usuario = Bank.Modulos.Identidade.Contratos.UsuarioId.De(cartao.Conta.UsuarioId);
        await using var notificacoes = Api.CriarContextoNotificacoes();
        var gravadas = await notificacoes.NotificacoesCliente.AsNoTracking().Where(n => n.UsuarioId == usuario)
            .Select(n => n.Tipo + "@" + n.CriadoEm.ToString("O", System.Globalization.CultureInfo.InvariantCulture)).ToListAsync(TestContext.Current.CancellationToken);
        await using var mensageria = Api.CriarContexto();
        var eventos = mensageria.EventosOutbox.AsNoTracking().AsEnumerable()
            .Where(e => e.Tipo.StartsWith("cartoes.", StringComparison.Ordinal) && e.Payload.Contains(cartao.Conta.UsuarioId.ToString(), StringComparison.Ordinal))
            .Select(e => $"{e.Tipo}@{e.OcorridoEm:O} publicado={e.PublicadoEm:O}");
        return $"Relógio da API: {Api.Relogio.GetUtcNow():O}. Gravadas: [{string.Join(", ", gravadas)}]. Eventos: [{string.Join(", ", eventos)}].";
    }
}

/// <summary>API de Cartões com relógio ajustável e Worker no mesmo relógio, com a rotina desligada (a API a executa).</summary>
public sealed class AmbienteNotificacoesFatura : IAsyncLifetime
{
    private BankWorkerFactory? _worker;

    public CartoesApiFactory Api { get; } = new();

    public BankWorkerFactory Worker => _worker ?? throw new InvalidOperationException("Ambiente não inicializado.");

    public async ValueTask InitializeAsync()
    {
        await Api.InitializeAsync();
        _ = Api.Server;
        var broker = await RabbitMqCompartilhado.CriarVirtualHostAsync();
        _worker = new BankWorkerFactory(Api.ConnectionString, broker, servicos => servicos.AddSingleton<TimeProvider>(Api.Relogio), Api.Bandeira, Api.ChaveCartoes);
        await _worker.IniciarProntoAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_worker is not null)
        {
            await _worker.DisposeAsync();
        }

        await Api.DisposeAsync();
    }
}
