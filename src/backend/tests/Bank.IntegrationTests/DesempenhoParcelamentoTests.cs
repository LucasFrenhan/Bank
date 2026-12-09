using System.Diagnostics;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;

namespace Bank.IntegrationTests;

/// <summary>
/// Meta de desempenho do plano (specs/026-parcelamento-compras, plan.md "Performance Goals"; T035): a unidade de
/// trabalho de uma aprovação em 24x (bloqueio do cartão, 24 faturas abertas ou atualizadas, 24 lançamentos, autorização e
/// compra) fica abaixo de 100 ms no p95 localmente e de 250 ms no CI. Mede só o banco, sem HTTP nem bandeira. Roda
/// sozinho (coleção sem paralelismo), para a medida não depender da carga dos outros testes.
/// </summary>
[Collection(nameof(DesempenhoIsolado))]
public class DesempenhoParcelamentoTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>
{
    private const int Aprovacoes = 50;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Aprovacao24x_P95AbaixoDaMeta()
    {
        using var client = factory.CreateClient();
        var cartaoTeste = await ApiBandeiraExterna.CriarPfComCartaoAsync(factory, client, 5000m);
        var usuario = Bank.Modulos.Identidade.Contratos.UsuarioId.De(cartaoTeste.Conta.UsuarioId);
        var agora = DateTimeOffset.UtcNow;
        var hoje = DateOnly.FromDateTime(agora.UtcDateTime);
        var plano = PlanoParcelamento.Criar(1000.00m, PlanoParcelamento.MaximoParcelas).Valor;

        var duracoes = new List<double>();
        for (var i = 0; i < Aprovacoes + 1; i++)
        {
            await using var escopo = factory.Services.CreateAsyncScope();
            var cartoes = escopo.ServiceProvider.GetRequiredService<ICartaoRepositorio>();
            var faturas = escopo.ServiceProvider.GetRequiredService<IFaturaRepositorio>();
            var unidade = escopo.ServiceProvider.GetRequiredService<IUnidadeDeCartoes>();
            var cartaoId = (await cartoes.ObterDoUsuarioAsync(usuario, Ct))!.Id;

            var inicio = Stopwatch.GetTimestamp();
            await unidade.IniciarAsync(Ct);
            var cartao = (await cartoes.BloquearAsync(cartaoId, Ct))!;
            var competencia = CompetenciaFatura.De(hoje);
            var primeira = await faturas.ObterOuAbrirNaoPagaAsync(cartao.Id, competencia, agora, Ct);
            var cobranca = ReferenciaCobranca.De(Guid.CreateVersion7());
            var autorizacao = AutorizacaoCartao.Aprovar(cobranca, plano, cartao, Guid.NewGuid(), AutorizacaoBandeiraId.De(Guid.NewGuid()), "A1B2C3", agora);
            var compra = CompraCartao.De(autorizacao, cobranca, "Desempenho", plano, primeira, "Loja", hoje, agora);
            cartoes.Adicionar(autorizacao);
            cartoes.Adicionar(compra);
            for (var n = 1; n <= plano.Parcelas; n++)
            {
                var fatura = n == 1 ? primeira : await faturas.ObterOuAbrirNaoPagaAsync(cartao.Id, competencia.Somar(n - 1), agora, Ct);
                faturas.Adicionar(fatura.Lancar(compra, n, plano.ValorDaParcela(n), agora));
            }

            Assert.Equal(ResultadoGravacaoCartoes.Ok, await unidade.ConfirmarAsync(Ct));
            if (i > 0)
            {
                duracoes.Add(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds); // a primeira aquece o EF e a conexão
            }
        }

        duracoes.Sort();
        var p95 = duracoes[(int)Math.Ceiling(duracoes.Count * 0.95) - 1];
        var meta = Environment.GetEnvironmentVariable("CI") is { Length: > 0 } ? 250 : 100;
        Assert.True(p95 < meta, $"p95 de {p95:F1} ms (meta {meta} ms).");
    }
}

/// <summary>Testes de tempo que rodam depois dos paralelos, sozinhos.</summary>
[CollectionDefinition(nameof(DesempenhoIsolado), DisableParallelization = true)]
public sealed class DesempenhoIsolado;
