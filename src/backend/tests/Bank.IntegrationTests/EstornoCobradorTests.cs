using System.Net;
using System.Text.Json;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Bank.Modulos.Cartoes.Application.Estornos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>Compra paga com cartão: o cliente HTTP, o cartão do pagador, o lojista e a cobrança.</summary>
public sealed record CompraComCartao(HttpClient Client, CartaoTeste Cartao, ContaTeste Lojista, Guid Cobranca) : IDisposable
{
    public void Dispose() => Client.Dispose();
}

/// <summary>
/// O que o Worker faz no estorno, chamado direto sobre a API dos testes (specs/027-pagamento-parcial-estorno, R6, R7):
/// entrega os pedidos e as liberações do outbox à bandeira simulada, busca os avisos de decisão e expira os estornos.
/// </summary>
internal sealed class WorkerDeEstornos(CartoesApiFactory factory)
{
    private readonly HashSet<string> _entregues = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async Task<CompraComCartao> ComprarAsync(decimal valor, DateTimeOffset quando, decimal limite = 5000m)
    {
        var client = factory.CreateClient();
        var cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, limite);
        var lojista = await CriarLojistaAsync(factory, client);
        factory.Relogio.Agora = quando;
        var cobranca = await ApiCartoes.ComprarAsync(client, cartao, lojista, valor);
        factory.Bandeira.ConfirmarTodas(); // a confirmação da reserva, que o Worker faria
        return new CompraComCartao(client, cartao, lojista, cobranca);
    }

    public static Task<HttpResponseMessage> PedirAsync(CompraComCartao compra, Guid? chave = null, string? token = null) =>
        PostAsync(compra.Client, token ?? compra.Lojista.Token, $"{Cobrancas}/{compra.Cobranca}/estorno", chave: chave ?? Guid.NewGuid());

    public static async Task<JsonElement> PedirOkAsync(CompraComCartao compra, Guid? chave = null)
    {
        using var resposta = await PedirAsync(compra, chave);
        var texto = await resposta.Content.ReadAsStringAsync(Ct);
        Assert.True(resposta.StatusCode == HttpStatusCode.Accepted, texto);
        return JsonDocument.Parse(texto).RootElement;
    }

    public static Task<JsonElement> CobrancaAsync(CompraComCartao compra, string? token = null) =>
        GetOkAsync(compra.Client, token ?? compra.Lojista.Token, $"{Cobrancas}/{compra.Cobranca}");

    /// <summary>Consumidor de <c>cartoes.estorno-solicitado</c>: pede à bandeira e grava o envio.</summary>
    public async Task EntregarPedidosAsync()
    {
        foreach (var (id, evento) in await NovosEventosAsync("cartoes.estorno-solicitado"))
        {
            await NaUnidadeAsync(escopo => ActivatorUtilities.CreateInstance<AvisosBandeira>(escopo.ServiceProvider).SolicitarEstornoAsync(
                new EstornoSolicitadoNoBank(EstornoId.De(evento.GetProperty("estornoId").GetGuid()), AutorizacaoBandeiraId.De(evento.GetProperty("autorizacaoBandeiraId").GetGuid())),
                Ct));
            _entregues.Add(id);
        }
    }

    /// <summary>Consumidor de <c>cartoes.limite-liberado</c>, só para o cartão da compra.</summary>
    public async Task<decimal> EntregarLiberacoesAsync(CompraComCartao compra)
    {
        var total = 0m;
        foreach (var (id, evento) in (await NovosEventosAsync("cartoes.limite-liberado")).Where(e => DoCartao(e.Corpo, compra)))
        {
            var valor = evento.GetProperty("valor").GetDecimal();
            await NaUnidadeAsync(escopo => ActivatorUtilities.CreateInstance<AvisosBandeira>(escopo.ServiceProvider).LiberarLimiteAsync(
                new LimiteLiberadoNoBank(
                    CartaoId.De(evento.GetProperty("cartaoId").GetGuid()), CartaoBandeiraId.De(evento.GetProperty("cartaoBandeiraId").GetGuid()),
                    evento.GetProperty("liberacaoId").GetGuid(), valor),
                Ct));
            _entregues.Add(id);
            total += valor;
        }

        return total;
    }

    /// <summary>Uma rodada da busca de avisos, como o serviço hospedado do Worker.</summary>
    public Task ReceberAvisosAsync() =>
        ActivatorUtilities.CreateInstance<AvisosEstornoHospedado>(factory.Services).RodadaAsync(50, Ct);

    /// <summary>Uma rodada da expiração.</summary>
    public async Task<int> ExpirarAsync()
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var expirar = escopo.ServiceProvider.GetRequiredService<ExpirarEstornos>();
        var expirados = 0;
        foreach (var id in await expirar.ListarAsync(Ct))
        {
            await using var escopoDoEstorno = factory.Services.CreateAsyncScope();
            expirados += await escopoDoEstorno.ServiceProvider.GetRequiredService<ExpirarEstornos>().ExpirarAsync(id, Ct) ? 1 : 0;
        }

        return expirados;
    }

    /// <summary>O estorno na bandeira, pelo id do estorno no Bank (chave do pedido).</summary>
    public Bank.IntegrationTests.Simulacao.BandeiraSimulada.EstornoSimulado NaBandeira(JsonElement cobranca) =>
        factory.Bandeira.EstornoDoEmissor(EstornoDoBank(cobranca))!;

    /// <summary>Eventos <c>cartoes.limite-liberado</c> do cartão da compra.</summary>
    public async Task<List<JsonElement>> LiberacoesAsync(CompraComCartao compra) =>
        [.. (await EventosAsync("cartoes.limite-liberado")).Where(e => DoCartao(e.Corpo, compra)).Select(e => e.Corpo)];

    private bool DoCartao(JsonElement evento, CompraComCartao compra) =>
        evento.GetProperty("cartaoBandeiraId").GetGuid() == factory.Bandeira.CartaoPorNumero(compra.Cartao.Numero)!.Id;

    public async Task<List<(string Id, JsonElement Corpo)>> EventosAsync(string tipo)
    {
        await using var contexto = factory.CriarContexto();
        var eventos = await contexto.EventosOutbox.AsNoTracking().Where(e => e.Tipo == tipo).OrderBy(e => e.OcorridoEm).ToListAsync(Ct);
        return [.. eventos.Select(e => (e.Id.Valor.ToString(), JsonDocument.Parse(e.Payload).RootElement))];
    }

    /// <summary>Id do estorno mais recente da cobrança, no Bank.</summary>
    private Guid EstornoDoBank(JsonElement cobranca)
    {
        using var contexto = factory.CriarContextoCartoes();
        var referencia = Bank.Modulos.Cartoes.Contratos.ReferenciaCobranca.De(cobranca.GetProperty("cobrancaId").GetGuid());
        return contexto.Estornos.AsNoTracking().Where(e => e.CobrancaId == referencia).OrderByDescending(e => e.SolicitadoEm).First().Id.Valor;
    }

    private async Task<List<(string Id, JsonElement Corpo)>> NovosEventosAsync(string tipo) =>
        [.. (await EventosAsync(tipo)).Where(e => !_entregues.Contains(e.Id))];

    private async Task NaUnidadeAsync(Func<AsyncServiceScope, Task> acao)
    {
        await using var escopo = factory.Services.CreateAsyncScope();
        var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeCartoes>();
        await unidade.IniciarAsync(Ct);
        await acao(escopo);
        await unidade.ConfirmarAsync(Ct);
    }
}

/// <summary>
/// Estorno pedido pelo cobrador, de ponta a ponta na API com a bandeira simulada (specs/027-pagamento-parcial-estorno, US2;
/// quickstart §3; T060): suspensão ou débito no pedido, aprovação com abatimento e liberação de limite, recusa, expiração
/// com devolução, aprovação tardia, crédito em fatura paga liberando limite só na apuração, e os erros do contrato.
/// </summary>
public class EstornoCobradorTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private readonly WorkerDeEstornos _worker = new(factory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Relogio.Agora = null;
        factory.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Quickstart3_PendenteSuspenso_Aprovado_AbateELibera()
    {
        using var compra = await _worker.ComprarAsync(300.00m, Brasilia(2027, 5, 15, 10));
        factory.Relogio.Agora = Brasilia(2027, 5, 20, 10);
        var antes = await WorkerDeEstornos.CobrancaAsync(compra);
        Assert.Equal((true, 0.00m), (antes.GetProperty("estornoDisponivel").GetProperty("disponivel").GetBoolean(), antes.GetProperty("estornoDisponivel").GetProperty("valorADebitar").GetDecimal()));

        // 1. Pedido: 202, aguardando a bandeira, recebível suspenso e nenhum débito do lojista.
        var pedido = await WorkerDeEstornos.PedirOkAsync(compra);
        Assert.Equal(("AguardandoBandeira", "Cobrador"), (pedido.GetProperty("estorno").GetProperty("estado").GetString(), pedido.GetProperty("estorno").GetProperty("origem").GetString()));
        Assert.Equal((false, "estorno-ja-existente"), (pedido.GetProperty("estornoDisponivel").GetProperty("disponivel").GetBoolean(), pedido.GetProperty("estornoDisponivel").GetProperty("motivo").GetString()));
        Assert.True((await RecebivelDaCobrancaAsync(compra.Client, compra.Lojista, compra.Cobranca)).GetProperty("suspenso").GetBoolean());
        Assert.Equal(0m, await SaldoAsync(compra.Client, compra.Lojista));

        // 2. O Worker envia o pedido; a bandeira aprova; o aviso é aplicado.
        await _worker.EntregarPedidosAsync();
        var naBandeira = _worker.NaBandeira(pedido);
        factory.Bandeira.Decidir(naBandeira.Id, aprovado: true);
        await _worker.ReceberAvisosAsync();
        Assert.Equal(0, factory.Bandeira.AvisosPendentes());

        var depois = await WorkerDeEstornos.CobrancaAsync(compra);
        Assert.Equal("Aprovado", depois.GetProperty("estorno").GetProperty("estado").GetString());
        Assert.Equal("Cancelado", (await RecebivelDaCobrancaAsync(compra.Client, compra.Lojista, compra.Cobranca)).GetProperty("situacao").GetString());
        var fatura = await FaturaAsync(compra.Client, compra.Cartao, "2027-06");
        Assert.Equal(0.00m, fatura.GetProperty("total").GetDecimal());
        var lancamentos = fatura.GetProperty("lancamentos").EnumerateArray().ToList();
        Assert.Equal("Aprovado", lancamentos.Single(l => l.GetProperty("tipo").GetString() == "Compra").GetProperty("estorno").GetProperty("estado").GetString());
        Assert.Equal(-300.00m, lancamentos.Single(l => l.GetProperty("tipo").GetString() == "Estorno").GetProperty("valor").GetDecimal());

        // 3. A liberação do abatido chega à bandeira; o pagador vê o estorno, sem o valor debitado nem a disponibilidade.
        Assert.Equal(300.00m, await _worker.EntregarLiberacoesAsync(compra));
        Assert.Equal(0m, factory.Bandeira.CartaoPorNumero(compra.Cartao.Numero)!.Utilizado);
        var doPagador = await WorkerDeEstornos.CobrancaAsync(compra, compra.Cartao.Conta.Token);
        Assert.Equal("Aprovado", doPagador.GetProperty("estorno").GetProperty("estado").GetString());
        Assert.Equal(JsonValueKind.Null, doPagador.GetProperty("estorno").GetProperty("valorDebitado").ValueKind);
        Assert.Equal(JsonValueKind.Null, doPagador.GetProperty("estornoDisponivel").ValueKind);
    }

    [Fact]
    public async Task Recusado_RetomaORecebivel_ComMotivo_ENovoPedidoPermitido()
    {
        using var compra = await _worker.ComprarAsync(120.00m, Brasilia(2027, 5, 15, 10));
        factory.Relogio.Agora = Brasilia(2027, 5, 18, 10);
        var pedido = await WorkerDeEstornos.PedirOkAsync(compra);
        await _worker.EntregarPedidosAsync();

        factory.Bandeira.Decidir(_worker.NaBandeira(pedido).Id, aprovado: false, motivo: "Prazo da loja");
        await _worker.ReceberAvisosAsync();

        var estorno = (await WorkerDeEstornos.CobrancaAsync(compra)).GetProperty("estorno");
        Assert.Equal(("Recusado", "Prazo da loja"), (estorno.GetProperty("estado").GetString(), estorno.GetProperty("motivo").GetString()));
        var recebivel = await RecebivelDaCobrancaAsync(compra.Client, compra.Lojista, compra.Cobranca);
        Assert.Equal(("Pendente", false), (recebivel.GetProperty("situacao").GetString(), recebivel.GetProperty("suspenso").GetBoolean()));
        Assert.Equal(120.00m, (await FaturaAsync(compra.Client, compra.Cartao, "2027-06")).GetProperty("total").GetDecimal());

        factory.Relogio.Agora = Brasilia(2027, 5, 18, 11);
        Assert.Equal("AguardandoBandeira", (await WorkerDeEstornos.PedirOkAsync(compra)).GetProperty("estorno").GetProperty("estado").GetString());
    }

    [Fact]
    public async Task Antecipado_DebitaOLiquido_ExpiraEDevolve_AprovacaoTardiaDebitaDeNovo()
    {
        using var compra = await _worker.ComprarAsync(300.00m, Brasilia(2027, 5, 15, 10));
        factory.Relogio.Agora = Brasilia(2027, 5, 17, 10);
        var recebivel = await RecebivelDaCobrancaAsync(compra.Client, compra.Lojista, compra.Cobranca);
        using (var antecipado = await AnteciparAsync(compra.Client, compra.Lojista, recebivel.GetProperty("recebivelId").GetGuid()))
        {
            Assert.Equal(HttpStatusCode.OK, antecipado.StatusCode);
        }

        Assert.Equal(294.00m, await SaldoAsync(compra.Client, compra.Lojista));
        Assert.Equal(294.00m, (await WorkerDeEstornos.CobrancaAsync(compra)).GetProperty("estornoDisponivel").GetProperty("valorADebitar").GetDecimal());

        // Pedido: debita o líquido.
        var pedido = await WorkerDeEstornos.PedirOkAsync(compra);
        Assert.Equal(294.00m, pedido.GetProperty("estorno").GetProperty("valorDebitado").GetDecimal());
        Assert.Equal(0m, await SaldoAsync(compra.Client, compra.Lojista));
        await _worker.EntregarPedidosAsync();

        // 48 h sem decisão: expira e devolve.
        factory.Relogio.Agora = Brasilia(2027, 5, 19, 10, 0, 1);
        Assert.True(await _worker.ExpirarAsync() >= 1); // a classe compartilha o banco: pode expirar estornos de outros testes
        Assert.Equal("Expirado", (await WorkerDeEstornos.CobrancaAsync(compra)).GetProperty("estorno").GetProperty("estado").GetString());
        Assert.Equal(294.00m, await SaldoAsync(compra.Client, compra.Lojista));

        // A bandeira aprova depois: tardia, débito de novo e abatimento na fatura.
        factory.Bandeira.Decidir(_worker.NaBandeira(pedido).Id, aprovado: true);
        await _worker.ReceberAvisosAsync();

        Assert.Equal("Aprovado", (await WorkerDeEstornos.CobrancaAsync(compra)).GetProperty("estorno").GetProperty("estado").GetString());
        Assert.Equal(0m, await SaldoAsync(compra.Client, compra.Lojista));
        Assert.Equal(0.00m, (await FaturaAsync(compra.Client, compra.Cartao, "2027-06")).GetProperty("total").GetDecimal());
        Assert.Equal(0m, await DiferencaSaldoRazaoAsync(factory, compra.Lojista.CarteiraId));
    }

    /// <summary>US2 cenários 13 a 15: crédito em fatura paga; o limite só volta quando o crédito é usado, na apuração.</summary>
    [Fact]
    public async Task CreditoEmFaturaPaga_LiberaSoNaApuracao_SobraNaSeguinte()
    {
        using var compra = await _worker.ComprarAsync(1000.00m, Brasilia(2027, 5, 15, 10));
        await factory.ProcessarEmAsync(Brasilia(2027, 6, 8, 0, 0, 0));
        factory.Relogio.Agora = Brasilia(2027, 6, 9, 10);
        using (var paga = await PagarFaturaAsync(compra.Client, compra.Cartao, "2027-06"))
        {
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        var pedido = await WorkerDeEstornos.PedirOkAsync(compra);
        await _worker.EntregarPedidosAsync();
        factory.Bandeira.Decidir(_worker.NaBandeira(pedido).Id, aprovado: true);
        await _worker.ReceberAvisosAsync();

        Assert.Empty(await _worker.LiberacoesAsync(compra)); // nada abatido: o crédito espera a apuração
        var julho = await FaturaAsync(compra.Client, compra.Cartao, "2027-07");
        Assert.Equal((1000.00m, 0.00m), (julho.GetProperty("creditoDisponivel").GetDecimal(), julho.GetProperty("total").GetDecimal()));
        Assert.Contains(julho.GetProperty("lancamentos").EnumerateArray(), l => l.GetProperty("tipo").GetString() == "CreditoEstorno");

        factory.Relogio.Agora = Brasilia(2027, 6, 20, 10);
        await ComprarAsync(compra.Client, compra.Cartao, compra.Lojista, 400.00m);
        factory.Bandeira.ConfirmarTodas();
        await factory.ProcessarEmAsync(Brasilia(2027, 7, 8, 0, 0, 0));

        var liberacao = Assert.Single(await _worker.LiberacoesAsync(compra));
        Assert.Equal(400.00m, liberacao.GetProperty("valor").GetDecimal());
        factory.Relogio.Agora = Brasilia(2027, 7, 8, 10);
        Assert.Equal("Encerrada", (await FaturaAsync(compra.Client, compra.Cartao, "2027-07")).GetProperty("situacao").GetString());
        var agosto = await FaturaAsync(compra.Client, compra.Cartao, "2027-08");
        Assert.Equal(600.00m, agosto.GetProperty("creditoDisponivel").GetDecimal());
        Assert.Equal(400.00m, await _worker.EntregarLiberacoesAsync(compra));
    }

    [Fact]
    public async Task IniciadoPelaBandeira_SemPedido_AplicadoComOrigemBandeira()
    {
        using var compra = await _worker.ComprarAsync(80.00m, Brasilia(2027, 5, 15, 10));
        factory.Relogio.Agora = Brasilia(2027, 5, 16, 10);
        var autorizacao = factory.Bandeira.Autorizacoes().Single(a => a.CartaoId == factory.Bandeira.CartaoPorNumero(compra.Cartao.Numero)!.Id);

        factory.Bandeira.EstornarPelaBandeira(autorizacao.Id);
        await _worker.ReceberAvisosAsync();

        var estorno = (await WorkerDeEstornos.CobrancaAsync(compra)).GetProperty("estorno");
        Assert.Equal(("Aprovado", "Bandeira"), (estorno.GetProperty("estado").GetString(), estorno.GetProperty("origem").GetString()));
        Assert.Equal("Cancelado", (await RecebivelDaCobrancaAsync(compra.Client, compra.Lojista, compra.Cobranca)).GetProperty("situacao").GetString());
    }

    [Fact]
    public async Task Erros_401_403_404_E_ProblemDetailsDosErrosNovos()
    {
        using var compra = await _worker.ComprarAsync(50.00m, Brasilia(2027, 5, 15, 10));
        factory.Relogio.Agora = Brasilia(2027, 5, 16, 10);

        using (var semToken = await compra.Client.PostAsync(new Uri($"{Cobrancas}/{compra.Cobranca}/estorno", UriKind.Relative), null, Ct))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, semToken.StatusCode);
        }

        using (var pagador = await WorkerDeEstornos.PedirAsync(compra, token: compra.Cartao.Conta.Token))
        {
            Assert.Equal(HttpStatusCode.Forbidden, pagador.StatusCode);
        }

        var outro = await CriarLojistaAsync(factory, compra.Client);
        using (var deOutro = await WorkerDeEstornos.PedirAsync(compra, token: outro.Token))
        {
            await ApiBank.AssertProblemaAsync(deOutro, HttpStatusCode.NotFound, Tipo("cobranca-nao-encontrada"));
        }

        var pendente = await EmitirAsync(compra.Client, compra.Lojista, 10m);
        using (var naoPaga = await PostAsync(compra.Client, compra.Lojista.Token, $"{Cobrancas}/{pendente}/estorno", chave: Guid.NewGuid()))
        {
            await ApiBank.AssertProblemaAsync(naoPaga, HttpStatusCode.Conflict, Tipo("cobranca-nao-estornavel"));
        }

        using (var semChave = await PostAsync(compra.Client, compra.Lojista.Token, $"{Cobrancas}/{compra.Cobranca}/estorno"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, semChave.StatusCode);
        }

        var chave = Guid.NewGuid();
        await WorkerDeEstornos.PedirOkAsync(compra, chave);
        Assert.Equal("AguardandoBandeira", (await WorkerDeEstornos.PedirOkAsync(compra, chave)).GetProperty("estorno").GetProperty("estado").GetString());
        using (var duplicado = await WorkerDeEstornos.PedirAsync(compra))
        {
            await ApiBank.AssertProblemaAsync(duplicado, HttpStatusCode.Conflict, Tipo("estorno-ja-existente"));
        }

        using var tarde = await _worker.ComprarAsync(50.00m, Brasilia(2027, 5, 15, 10));
        factory.Relogio.Agora = Brasilia(2027, 6, 15, 10); // 31 dias depois
        using (var foraDoPrazo = await WorkerDeEstornos.PedirAsync(tarde))
        {
            await ApiBank.AssertProblemaAsync(foraDoPrazo, HttpStatusCode.UnprocessableEntity, Tipo("prazo-estorno-encerrado"));
        }

        Assert.Equal("prazo-estorno-encerrado", (await WorkerDeEstornos.CobrancaAsync(tarde)).GetProperty("estornoDisponivel").GetProperty("motivo").GetString());
    }
}

/// <summary>Worker com a busca de avisos de estorno a cada 1 s (specs/027-pagamento-parcial-estorno, T060).</summary>
public sealed class AmbienteEstornos : AmbienteMensageria
{
    protected override void ConfigurarServicosDoWorker(IServiceCollection services) =>
        services.PostConfigure<Bank.Modulos.Cartoes.Application.Cartoes.CartoesOptions>(o => o.Estorno.IntervaloAvisos = TimeSpan.FromSeconds(1));
}

/// <summary>
/// O estorno de ponta a ponta com o Worker hospedado: o pedido sai pelo outbox até a bandeira, a decisão volta pela busca de
/// avisos e a liberação do limite abatido chega à bandeira (specs/027-pagamento-parcial-estorno, quickstart §3; T060).
/// </summary>
[Collection(nameof(AvisosBandeiraEmSequencia))]
public class EstornoComWorkerTests(AmbienteEstornos ambiente) : IClassFixture<AmbienteEstornos>, IDisposable
{
    public void Dispose()
    {
        ambiente.Api.Bandeira.Normalizar();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task PedidoNaBandeira_Aprovacao_AplicadaPeloWorker_ELimiteLiberado()
    {
        await ambiente.Worker.IniciarProntoAsync();
        var bandeira = ambiente.Api.Bandeira;
        using var client = ambiente.Api.CreateClient();
        var cartao = await EmitirCartaoAsync(client, await CriarPfAsync(client));
        var lojista = await CriarPjAsync(client);
        var cobranca = await ComprarAsync(client, cartao, lojista, 200.00m);
        var naBandeira = bandeira.CartaoPorNumero(cartao.Numero)!;
        Assert.True(await BankWorkerFactory.AguardarAsync(() => bandeira.Autorizacoes().Any(a => a.CartaoId == naBandeira.Id && a.Confirmada)));

        using (var pedido = await PostAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}/estorno", chave: Guid.NewGuid()))
        {
            Assert.Equal(HttpStatusCode.Accepted, pedido.StatusCode);
        }

        Bank.IntegrationTests.Simulacao.BandeiraSimulada.EstornoSimulado? estorno = null;
        Assert.True(await BankWorkerFactory.AguardarAsync(() =>
        {
            estorno = bandeira.Estornos().SingleOrDefault(e => bandeira.Autorizacoes().Any(a => a.Id == e.AutorizacaoId && a.CartaoId == naBandeira.Id));
            return estorno is not null;
        }));

        bandeira.Decidir(estorno!.Id, aprovado: true);

        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
            (await GetOkAsync(client, lojista.Token, $"{Cobrancas}/{cobranca}")).GetProperty("estorno").GetProperty("estado").GetString() == "Aprovado"));
        Assert.True(await BankWorkerFactory.AguardarAsync(() => naBandeira.Utilizado == 0m && bandeira.AvisosPendentes() == 0));
    }
}
