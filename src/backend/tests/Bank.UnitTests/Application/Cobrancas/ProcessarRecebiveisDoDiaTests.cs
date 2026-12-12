using Bank.Modulos.Cartoes.Application.Processamento;
using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Transferencias.Domain;
using Bank.UnitTests.Application.Cartoes;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cobrancas;

/// <summary>
/// Rotina diária de recebíveis (specs/014-cartao-credito-cobrancas, FR-022, FR-023, FR-031; research R7). Os casos de
/// lançamento e liberação de faturas estão em <see cref="ProcessarCartoesDoDiaTests"/> (specs/021-modulo-cartoes,
/// FR-014a, FR-026).
/// </summary>
public sealed class ProcessarRecebiveisDoDiaTests : IDisposable
{
    private readonly BancoCartoes _banco = new();
    private readonly LoggerCapturado<ProcessarRecebiveisDoDia> _logger = new();

    public void Dispose() => _banco.Dispose();

    /// <summary>Executa às 00:00 de Brasília do dia.</summary>
    private Task<ResumoProcessamento> ProcessarAsync(int ano, int mes, int dia)
    {
        _banco.Relogio.Agora = new DateTimeOffset(ano, mes, dia, 3, 0, 0, TimeSpan.Zero);
        return _banco.ProcessarRecebiveisDoDia(_logger).ExecutarAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SemTrabalho_OuDiaNaoUtil_NadaAcontece_SemMetricaNemLog()
    {
        Assert.Equal(ResumoProcessamento.Vazio, await ProcessarAsync(2026, 11, 25));
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, _banco.CriarPj(), 10m); // 25/11

        Assert.Equal(ResumoProcessamento.Vazio, await ProcessarAsync(2026, 11, 28)); // sábado
        Assert.Equal(ResumoProcessamento.Vazio, await ProcessarAsync(2026, 12, 25)); // feriado

        Assert.Empty(_logger.Registros);
        Assert.Empty(_banco.Medicoes);
        Assert.Empty(_banco.Lancamentos);
    }

    [Fact]
    public async Task RecebivelDevidoEhLiquidado()
    {
        var pj = _banco.CriarPj();
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, pj, 10m);

        Assert.Equal(new ResumoProcessamento(1, 0), await ProcessarAsync(2027, 1, 7));
        Assert.Equal((SituacaoRecebivel.Liquidado, 10m), (_banco.Recebiveis.Single().Situacao, pj.Carteira.Saldo));
        Assert.Equal((TipoLancamento.LiquidacaoRecebivel, 10m), (_banco.Lancamentos.Single().Tipo, _banco.Lancamentos.Single().Valor));
        Assert.Equal(ResumoProcessamento.Vazio, await ProcessarAsync(2027, 1, 8));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.processamento.recebiveis_liquidados");
    }

    /// <summary>Recebível suspenso pelo estorno (specs/027-pagamento-parcial-estorno, R8; T064).</summary>
    [Fact]
    public async Task Suspenso_NaoLiquida_RetomadoComDataPassada_LiquidaNaRodadaSeguinte()
    {
        var pj = _banco.CriarPj();
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, pj, 10m);
        var recebivel = _banco.Recebiveis.Single();
        recebivel.Suspender(_banco.Relogio.Agora);

        Assert.Equal(ResumoProcessamento.Vazio, await ProcessarAsync(2027, 1, 7));
        Assert.Equal((SituacaoRecebivel.Pendente, 0m), (recebivel.Situacao, pj.Carteira.Saldo));

        recebivel.Retomar();

        Assert.Equal(new ResumoProcessamento(1, 0), await ProcessarAsync(2027, 1, 8));
        Assert.Equal((SituacaoRecebivel.Liquidado, 10m), (recebivel.Situacao, pj.Carteira.Saldo));
    }

    [Fact]
    public async Task FalhaNaLiquidacao_EAntecipadoDuranteARodada()
    {
        var pj = _banco.CriarPj();
        var (_, cartao, _) = _banco.CriarPfComCartao();
        var (a, b) = (_banco.Comprar(cartao, pj, 10m).Recebivel, _banco.Comprar(cartao, pj, 20m).Recebivel);
        await ProcessarAsync(2026, 12, 8);
        _banco.FalharAoBloquear = a.Id.Valor;
        _banco.AoBloquear = () =>
        {
            // Outra requisição antecipou o segundo enquanto a rodada esperava o bloqueio.
            _banco.AoBloquear = null;
            b.Antecipar(CartoesDeTeste.Hoje, Guid.NewGuid(), CartoesDeTeste.Agora);
        };

        Assert.Equal(new ResumoProcessamento(0, 1), await ProcessarAsync(2027, 1, 7));

        Assert.Equal(0m, pj.Carteira.Saldo);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.processamento.falhas" && m.Tags["etapa"] == "liquidacao");
    }
}
