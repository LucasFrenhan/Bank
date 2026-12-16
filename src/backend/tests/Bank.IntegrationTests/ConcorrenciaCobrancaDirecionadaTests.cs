using System.Net;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Ações simultâneas sobre a mesma cobrança direcionada, com a bandeira lenta (specs/030-cobrancas-recebidas, SC-004; R3,
/// R4; T056): uma só vence, com um evento, e a aprovação que perde não deixa compra, autorização nem limite comprometido.
/// </summary>
public class ConcorrenciaCobrancaDirecionadaTests(SemCircuitoApiFactory factory) : IClassFixture<SemCircuitoApiFactory>, IDisposable
{
    private static readonly TimeSpan BandeiraLenta = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan NoMeioDaAprovacao = TimeSpan.FromMilliseconds(250);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        factory.Bandeira.Normalizar();
        factory.Relogio.Agora = null;
        GC.SuppressFinalize(this);
    }

    private sealed record Cenario(HttpClient Client, ContaTeste Lojista, CartaoTeste Pf, Guid Cobranca) : IDisposable
    {
        public void Dispose() => Client.Dispose();

        public async Task<HttpStatusCode> AprovarAsync() => await StatusAsync(Pf.Conta, "aprovar", Guid.NewGuid());

        public async Task<HttpStatusCode> RecusarAsync() => await StatusAsync(Pf.Conta, "recusar");

        public async Task<HttpStatusCode> CancelarAsync() => await StatusAsync(Lojista, "cancelar");

        private async Task<HttpStatusCode> StatusAsync(ContaTeste conta, string acao, Guid? chave = null)
        {
            using var resposta = await PostAsync(Client, conta.Token, $"{Cobrancas}/{Cobranca}/{acao}", chave: chave);
            return resposta.StatusCode;
        }
    }

    private async Task<Cenario> CriarAsync(int prazoDias = 7)
    {
        var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var pf = await CriarPfComCartaoAsync(factory, client);
        return new Cenario(client, lojista, pf, await RecusaCobrancaTests.EmitirParaAsync(client, lojista, pf.Conta, prazoDias));
    }

    private async Task<ResumoExpiracao> ExpirarAsync()
    {
        await using var escopo = factory.CriarEscopo();
        return await escopo.ServiceProvider.GetRequiredService<ExpirarCobrancas>().ExecutarAsync(Ct);
    }

    /// <summary>A situação gravada tem o evento dela e nenhum outro; só a paga tem compra, autorização e limite usado.</summary>
    private async Task<StatusCobranca> ConferirAsync(Cenario cenario)
    {
        factory.Bandeira.Normalizar();
        StatusCobranca status;
        int recebiveis;
        await using (var cobrancas = factory.CriarContextoCobrancas())
        {
            var id = CobrancaId.De(cenario.Cobranca);
            status = await cobrancas.Cobrancas.Where(c => c.Id == id).Select(c => c.Status).SingleAsync(Ct);
            recebiveis = await cobrancas.Recebiveis.CountAsync(r => r.CobrancaId == id, Ct);
        }

        await using (var mensageria = factory.CriarContexto())
        {
            var eventos = mensageria.EventosOutbox.AsNoTracking().AsEnumerable()
                .Where(e => e.Tipo.StartsWith("cobranca.", StringComparison.Ordinal) && e.Tipo != "cobranca.emitida" && e.Payload.Contains(cenario.Cobranca.ToString(), StringComparison.Ordinal))
                .Select(e => e.Tipo);
            Assert.Equal([$"cobranca.{status.ToString().ToLowerInvariant()}"], eventos);
        }

        var paga = status == StatusCobranca.Paga;
        await using var cartoes = factory.CriarContextoCartoes();
        var referencia = ReferenciaCobranca.De(cenario.Cobranca);
        var (compras, aprovadas) = (
            await cartoes.ComprasCartao.CountAsync(c => c.CobrancaId == referencia, Ct),
            await cartoes.AutorizacoesCartao.CountAsync(a => a.CobrancaId == referencia, Ct));
        var limite = await LimiteDisponivelAsync(cenario.Client, cenario.Pf);
        Assert.Equal(paga ? (1, 1, 1, 4750m) : (0, 0, 0, 5000m), (recebiveis, compras, aprovadas, limite));
        return status;
    }

    [Theory]
    [InlineData("recusar")]
    [InlineData("cancelar")]
    public async Task AcaoNoMeioDaAprovacao_AAprovacaoVence(string acao)
    {
        using var cenario = await CriarAsync();
        factory.Bandeira.Atraso = BandeiraLenta;

        var aprovacao = cenario.AprovarAsync();
        await Task.Delay(NoMeioDaAprovacao, Ct);
        var rival = await (acao == "recusar" ? cenario.RecusarAsync() : cenario.CancelarAsync());

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (await aprovacao, rival));
        Assert.Equal(StatusCobranca.Paga, await ConferirAsync(cenario));
    }

    /// <summary>Aprovação pedida no último segundo do prazo: vale o dia do pedido, e a rotina encontra a cobrança paga (R3).</summary>
    [Fact]
    public async Task ExpiracaoNoMeioDaAprovacaoDoUltimoSegundo_AAprovacaoVence()
    {
        factory.Relogio.Agora = Brasilia(2031, 3, 10);
        using var cenario = await CriarAsync(prazoDias: 1);
        factory.Relogio.Agora = Brasilia(2031, 3, 11, 23, 59, 59);
        factory.Bandeira.Atraso = BandeiraLenta;

        var aprovacao = cenario.AprovarAsync();
        await Task.Delay(NoMeioDaAprovacao, Ct);
        factory.Relogio.Agora = Brasilia(2031, 3, 12, 0);
        var rodada = await ExpirarAsync();

        Assert.Equal((HttpStatusCode.OK, 0, 0), (await aprovacao, rodada.Expiradas, rodada.Falhas));
        Assert.Equal(StatusCobranca.Paga, await ConferirAsync(cenario));
    }

    [Theory]
    [InlineData("recusar")]
    [InlineData("cancelar")]
    public async Task AprovacaoJuntoComOutraAcao_UmaSoVence(string acao)
    {
        for (var i = 0; i < 5; i++)
        {
            using var cenario = await CriarAsync();
            factory.Bandeira.Atraso = TimeSpan.FromMilliseconds(100);

            var respostas = await Task.WhenAll(acao == "recusar" ? cenario.RecusarAsync() : cenario.CancelarAsync(), cenario.AprovarAsync());

            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], respostas.Order());
            var status = await ConferirAsync(cenario);
            Assert.Equal(respostas[1] == HttpStatusCode.OK, status == StatusCobranca.Paga);
        }
    }

    [Fact]
    public async Task RecusaJuntoComCancelamento_UmaSoVence()
    {
        for (var i = 0; i < 5; i++)
        {
            using var cenario = await CriarAsync();

            var respostas = await Task.WhenAll(cenario.RecusarAsync(), cenario.CancelarAsync());

            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], respostas.Order());
            Assert.Equal(respostas[0] == HttpStatusCode.OK ? StatusCobranca.Recusada : StatusCobranca.Cancelada, await ConferirAsync(cenario));
        }
    }

    [Fact]
    public async Task AprovacaoDepoisDaExpiracao_NaoChegaABandeira()
    {
        factory.Relogio.Agora = Brasilia(2031, 6, 10);
        using var cenario = await CriarAsync(prazoDias: 1);
        factory.Relogio.Agora = Brasilia(2031, 6, 12, 0);

        var rodada = ExpirarAsync();
        var aprovacao = await cenario.AprovarAsync();

        Assert.Equal((1, HttpStatusCode.Conflict), ((await rodada).Expiradas, aprovacao));
        Assert.Equal(StatusCobranca.Expirada, await ConferirAsync(cenario));
    }
}
