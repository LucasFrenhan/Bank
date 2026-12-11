using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Faturas;
using Bank.Modulos.Cartoes.Domain;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>Simulação do pagamento parcial (specs/027-pagamento-parcial-estorno, contracts/bank-api.md; T020).</summary>
public sealed class SimularPagamentoTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private SimularPagamento Simular() => new(_banco, _banco, new MonitorDeOpcoes<CartoesOptions>(_banco.Opcoes), _banco.Calendario, _banco.Relogio);

    private UsuarioComCarteira ComFatura(decimal valor, bool liberar = true)
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        var compra = _banco.Comprar(cartao, _banco.CriarPj(), valor).Compra;
        _banco.LancamentosFatura.Add(_banco.Faturas[^1].LancarAVista(compra, _banco.Relogio.Agora));
        if (liberar)
        {
            _banco.Faturas[^1].Liberar(new DateOnly(2026, 12, 8), _banco.Relogio.Agora);
            _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        }

        return pf;
    }

    [Fact]
    public async Task Parcial_RestanteJurosEDestino()
    {
        var pf = ComFatura(1000m);

        var simulacao = (await Simular().ExecutarAsync(new SimularPagamentoConsulta(pf.Id, "2026-12", "300"), Ct)).Valor;

        Assert.Equal((300m, 1000m, 700m, 15m, 105m), (simulacao.Valor, simulacao.ValorAPagar, simulacao.Restante, simulacao.TaxaJurosPercentual, simulacao.Juros));
        Assert.Equal("2027-01", simulacao.CompetenciaDestino.ToString());
        Assert.Null(_banco.Faturas.Single().PagaEm); // só leitura
    }

    [Fact]
    public async Task Total_SemRestanteNemDestino()
    {
        var pf = ComFatura(1000m);

        var simulacao = (await Simular().ExecutarAsync(new SimularPagamentoConsulta(pf.Id, "2026-12", "1000.00"), Ct)).Valor;

        Assert.Equal((0m, 0m), (simulacao.Restante, simulacao.Juros));
        Assert.Null(simulacao.CompetenciaDestino);
    }

    [Fact]
    public async Task Vencida_ContaOsJurosDeAtraso()
    {
        var pf = ComFatura(1000m);
        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero); // 4 dias: 20,00 de juros

        var simulacao = (await Simular().ExecutarAsync(new SimularPagamentoConsulta(pf.Id, "2026-12", "306"), Ct)).Valor;

        Assert.Equal((1020m, 714m, 107.10m), (simulacao.ValorAPagar, simulacao.Restante, simulacao.Juros));
    }

    [Theory]
    [InlineData("299.99")]
    [InlineData("1000.01")]
    [InlineData("300.001")]
    [InlineData("abc")]
    [InlineData(null)]
    public async Task ValorInvalido_ErroNoCampoValor(string? valor)
    {
        var pf = ComFatura(1000m);

        var resultado = await Simular().ExecutarAsync(new SimularPagamentoConsulta(pf.Id, "2026-12", valor), Ct);

        Assert.Equal("valor", Assert.Single(resultado.Erros).Campo);
    }

    [Fact]
    public async Task FaturaAberta_NaoDisponivel()
    {
        var pf = ComFatura(1000m, liberar: false);

        Assert.Equal(ErrosFatura.NaoDisponivel, Assert.Single((await Simular().ExecutarAsync(new SimularPagamentoConsulta(pf.Id, "2026-12", "300"), Ct)).Erros));
        Assert.Equal(ErrosFatura.NaoEncontrada, Assert.Single((await Simular().ExecutarAsync(new SimularPagamentoConsulta(pf.Id, "2025-01", "300"), Ct)).Erros));
    }
}
