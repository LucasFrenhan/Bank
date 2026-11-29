using Bank.Modulos.Cartoes.Application.Processamento;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.UnitTests.Application.Transferencias;
using Microsoft.Extensions.Logging;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>
/// Rotina diária de Cartões (specs/014-cartao-credito-cobrancas, FR-022, FR-023, FR-031; research R7): os casos de
/// lançamento e liberação que eram de <see cref="ProcessarDiaTests"/> (specs/021-modulo-cartoes, FR-014a, FR-026).
/// </summary>
public sealed class ProcessarCartoesDoDiaTests : IDisposable
{
    private readonly BancoCartoes _banco = new();
    private readonly LoggerCapturado<ProcessarCartoesDoDia> _logger = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    /// <summary>Executa às 00:00 de Brasília do dia.</summary>
    private Task<ResumoProcessamentoCartoes> ProcessarAsync(int ano, int mes, int dia)
    {
        _banco.Relogio.Agora = new DateTimeOffset(ano, mes, dia, 3, 0, 0, TimeSpan.Zero);
        return _banco.ProcessarCartoesDoDia(_logger).ExecutarAsync(Ct);
    }

    [Fact]
    public async Task SemTrabalho_OuDiaNaoUtil_NadaAcontece_SemMetricaNemLog()
    {
        Assert.Equal(ResumoProcessamentoCartoes.Vazio, await ProcessarAsync(2026, 11, 25));
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, _banco.CriarPj(), 10m); // 25/11

        Assert.Equal(ResumoProcessamentoCartoes.Vazio, await ProcessarAsync(2026, 11, 28)); // sábado
        Assert.Equal(ResumoProcessamentoCartoes.Vazio, await ProcessarAsync(2026, 12, 25)); // feriado

        Assert.Empty(_logger.Registros);
        Assert.Empty(_banco.Medicoes);
        Assert.Empty(_banco.LancamentosFatura);
    }

    [Fact]
    public async Task LancaSoAsDeDiasAnteriores_ENaoRepete()
    {
        var pj = _banco.CriarPj();
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, pj, 10m); // 24/11
        _banco.Relogio.Agora = new DateTimeOffset(2026, 11, 25, 3, 0, 0, TimeSpan.Zero);
        _banco.Comprar(cartao, pj, 5m); // 25/11

        Assert.Equal(new ResumoProcessamentoCartoes(1, 0, 0), await ProcessarAsync(2026, 11, 25));
        Assert.Equal(ResumoProcessamentoCartoes.Vazio, await ProcessarAsync(2026, 11, 25));
        Assert.Equal(new ResumoProcessamentoCartoes(1, 0, 0), await ProcessarAsync(2026, 11, 26));

        Assert.Equal((15m, 2), (_banco.Faturas.Single().Total, _banco.LancamentosFatura.Count));
        Assert.Null(_banco.Faturas.Single().LiberadaEm);
    }

    [Fact]
    public async Task FaturaFechada_LancaELibera()
    {
        var pj = _banco.CriarPj();
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, pj, 10m);

        Assert.Equal(new ResumoProcessamentoCartoes(1, 1, 0), await ProcessarAsync(2026, 12, 8));
        Assert.Equal(SituacaoFatura.Disponivel, _banco.Faturas.Single().Situacao(new DateOnly(2026, 12, 8)));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.processamento.faturas_liberadas" && m.Valor == 1);
    }

    [Fact]
    public async Task FalhaEmUmItem_NaoParaOsDemais_EContaPorEtapa()
    {
        var pj = _banco.CriarPj();
        var (_, comFalha, _) = _banco.CriarPfComCartao();
        var (_, semFalha, _) = _banco.CriarPfComCartao();
        _banco.Comprar(comFalha, pj, 10m);
        _banco.Comprar(semFalha, pj, 20m);
        _banco.FalharAoBloquear = comFalha.Id.Valor;

        Assert.Equal(new ResumoProcessamentoCartoes(1, 1, 1), await ProcessarAsync(2026, 12, 8));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.processamento.falhas" && m.Tags["etapa"] == "lancamento");
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.processamento.execucoes" && m.Tags["resultado"] == "com-falhas");
        Assert.Contains(_logger.Registros, r => r.Nivel == LogLevel.Error);

        _banco.FalharAoBloquear = null;
        Assert.Equal(new ResumoProcessamentoCartoes(1, 1, 0), await ProcessarAsync(2026, 12, 8));
    }

    [Fact]
    public async Task Cancelamento_InterrompeSemContarFalha()
    {
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, _banco.CriarPj(), 10m);
        using var cancelamento = new CancellationTokenSource();
        _banco.AoBloquear = () =>
        {
            cancelamento.Cancel();
            cancelamento.Token.ThrowIfCancellationRequested();
        };
        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);

        await Assert.ThrowsAsync<OperationCanceledException>(() => _banco.ProcessarCartoesDoDia(_logger).ExecutarAsync(cancelamento.Token));

        Assert.Empty(_banco.LancamentosFatura);
    }
}
