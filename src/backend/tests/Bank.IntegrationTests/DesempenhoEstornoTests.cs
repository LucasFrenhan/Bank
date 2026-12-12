using System.Diagnostics;
using System.Net;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Estornos;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;

namespace Bank.IntegrationTests;

/// <summary>
/// Meta de desempenho do plano (specs/027-pagamento-parcial-estorno, plan.md "Performance Goals"; T106): aplicar a
/// aprovação do estorno de uma compra em 24x (bloqueios da cobrança, do recebível, do cartão e das faturas, 24 créditos,
/// liberação de limite, reação de Cobranças e registro do aviso) fica abaixo de 200 ms no p95 localmente e de 400 ms no
/// CI. Mede só a unidade de trabalho do aviso, sem HTTP nem bandeira; as compras são feitas antes, pela API.
/// </summary>
[Collection(nameof(DesempenhoIsolado))]
public class DesempenhoEstornoTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>
{
    private const int Estornos = 30;
    private const decimal Valor = 720.00m; // em 24x: R$ 892,80 com juros, parcelas de R$ 37,20
    private const int ComprasPorCartao = 5; // R$ 4.464,00, dentro do limite máximo de R$ 5.000,00

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AprovacaoDoEstorno24x_P95AbaixoDaMeta()
    {
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);

        var autorizacoes = new List<AutorizacaoBandeiraId>();
        CartaoTeste cartao = null!;
        for (var i = 0; i < Estornos + 1; i++)
        {
            if (i % ComprasPorCartao == 0)
            {
                cartao = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 5000m);
            }

            var cobranca = await EmitirAsync(client, lojista, Valor);
            using (var resposta = await PagarAsync(client, cartao, cobranca, corpo: new
            {
                nomeTitularCartao = "LUCAS SILVA", numeroCartao = cartao.Numero, validade = cartao.Validade, cvv = cartao.Cvv,
                parcelas = PlanoParcelamento.MaximoParcelas,
            }))
            {
                Assert.True(resposta.StatusCode == HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync(Ct));
            }

            autorizacoes.Add(await AutorizacaoNaBandeiraAsync(cobranca));
        }

        factory.Bandeira.ConfirmarTodas();

        var duracoes = new List<double>();
        for (var i = 0; i < autorizacoes.Count; i++)
        {
            await using var escopo = factory.Services.CreateAsyncScope();
            var receber = escopo.ServiceProvider.GetRequiredService<ReceberAvisoEstorno>();
            var aviso = new AvisoEstornoDaBandeira(
                AvisoEstornoBandeiraId.De(Guid.NewGuid()), AvisoEstornoDaBandeira.Aprovado, EstornoBandeiraId.De(Guid.NewGuid()),
                autorizacoes[i], "bandeira", Motivo: null, DateTimeOffset.UtcNow);

            var inicio = Stopwatch.GetTimestamp();
            var desfecho = await receber.ProcessarAsync(aviso, Ct);
            var duracao = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;

            Assert.Equal(DesfechoAvisoEstorno.Processado, desfecho);
            if (i > 0)
            {
                duracoes.Add(duracao); // o primeiro aquece o EF e a conexão
            }
        }

        await using (var contexto = factory.CriarContextoCartoes())
        {
            var creditos = await contexto.LancamentosFatura.AsNoTracking().CountAsync(l => l.Tipo == TipoLancamentoFatura.Estorno && l.Valor == -37.20m, Ct);
            Assert.True(creditos >= autorizacoes.Count * PlanoParcelamento.MaximoParcelas, $"{creditos} créditos de estorno.");
        }

        duracoes.Sort();
        var p95 = duracoes[(int)Math.Ceiling(duracoes.Count * 0.95) - 1];
        var meta = Environment.GetEnvironmentVariable("CI") is { Length: > 0 } ? 400 : 200;
        Assert.True(p95 < meta, $"p95 de {p95:F1} ms (meta {meta} ms).");
    }

    private async Task<AutorizacaoBandeiraId> AutorizacaoNaBandeiraAsync(Guid cobranca)
    {
        await using var contexto = factory.CriarContextoCartoes();
        var referencia = ReferenciaCobranca.De(cobranca);
        var autorizacao = await contexto.AutorizacoesCartao.AsNoTracking().SingleAsync(a => a.CobrancaId == referencia, Ct);
        return autorizacao.AutorizacaoBandeiraId!.Value;
    }
}
