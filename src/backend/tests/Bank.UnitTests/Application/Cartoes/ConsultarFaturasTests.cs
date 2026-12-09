using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Faturas;
using Bank.Modulos.Cartoes.Domain;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>
/// Período, sequência e ordem das faturas na consulta (specs/026-parcelamento-compras, US3; FR-014; T050). O dia de
/// fechamento é 7: a partir do dia 8, o ciclo de hoje é o da competência seguinte.
/// </summary>
public sealed class ConsultarFaturasTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private ListarFaturas Listar() =>
        new(_banco, _banco, new MonitorDeOpcoes<Bank.Modulos.Cartoes.Application.Cartoes.CartoesOptions>(_banco.Opcoes), _banco.Calendario, _banco.Relogio);

    private Fatura Abrir(Cartao cartao, string competencia, short sequencia = 1)
    {
        var fatura = Fatura.Abrir(cartao.Id, CompetenciaFatura.Criar(competencia).Valor, sequencia, _banco.Relogio.Agora);
        _banco.Faturas.Add(fatura);
        return fatura;
    }

    [Theory]
    [InlineData(5, "2026-12")] // antes do fechamento de dezembro
    [InlineData(7, "2026-12")] // no dia do fechamento
    [InlineData(8, "2027-01")] // depois do fechamento, o ciclo de hoje já é o de janeiro
    public async Task Periodo_PelaCompetenciaDoCicloDeHoje(int dia, string atual)
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        foreach (var competencia in new[] { "2026-11", "2026-12", "2027-01", "2027-02" })
        {
            Abrir(cartao, competencia);
        }

        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, dia, 15, 0, 0, TimeSpan.Zero);

        var itens = (await Listar().ExecutarAsync(new ListarFaturasConsulta(pf.Id, null, null), Ct)).Valor.Itens;

        Assert.All(itens, f => Assert.Equal(
            string.CompareOrdinal(f.Competencia.ToString(), atual) switch { < 0 => PeriodoFatura.Passada, 0 => PeriodoFatura.Atual, _ => PeriodoFatura.Futura },
            f.Periodo));
        Assert.Contains(itens, f => f.Periodo == PeriodoFatura.Futura);
    }

    [Fact]
    public async Task Ordem_CompetenciaESequenciaDecrescentes()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        Abrir(cartao, "2026-12");
        Abrir(cartao, "2027-02");
        Abrir(cartao, "2027-01", 1);
        Abrir(cartao, "2027-01", 2);

        var itens = (await Listar().ExecutarAsync(new ListarFaturasConsulta(pf.Id, null, null), Ct)).Valor.Itens;

        Assert.Equal(["2027-02/1", "2027-01/2", "2027-01/1", "2026-12/1"], itens.Select(f => $"{f.Competencia}/{f.Sequencia}"));
    }

    [Fact]
    public async Task CicloAtualSemFatura_AparecePraExibicaoComSequencia1()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        Abrir(cartao, "2027-03");

        var itens = (await Listar().ExecutarAsync(new ListarFaturasConsulta(pf.Id, null, null), Ct)).Valor.Itens;

        Assert.Equal([("2027-03", PeriodoFatura.Futura), ("2026-12", PeriodoFatura.Atual)], itens.Select(f => (f.Competencia.ToString(), f.Periodo)));
        Assert.Equal(1, itens[1].Sequencia);
    }

    [Fact]
    public async Task Obter_PorSequencia_EPadrao1()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        Abrir(cartao, "2026-12", 1);
        Abrir(cartao, "2026-12", 2);
        var obter = _banco.ObterFatura();

        Assert.Equal(1, (await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "2026-12"), Ct)).Valor.Sequencia);
        Assert.Equal(2, (await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "2026-12", "2"), Ct)).Valor.Sequencia);
        Assert.Equal(ErrosFatura.NaoEncontrada, Assert.Single((await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "2026-12", "3"), Ct)).Erros));
        Assert.Equal(ErrosFatura.NaoEncontrada, Assert.Single((await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "2027-05"), Ct)).Erros));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("1.5")]
    public async Task Obter_SequenciaInvalida_ErroNoCampo(string sequencia)
    {
        var (pf, _, _) = _banco.CriarPfComCartao();

        var erros = (await _banco.ObterFatura().ExecutarAsync(new ObterFaturaConsulta(pf.Id, "x", sequencia), Ct)).Erros;

        Assert.Equal(["competencia", "sequencia"], erros.Select(e => e.Campo));
    }

    [Fact]
    public async Task Obter_ParcelaERestante_NulosNaAVista()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        var plano = PlanoParcelamento.Criar(300.00m, 3).Valor;
        var faturas = new[] { Abrir(cartao, "2026-12"), Abrir(cartao, "2027-01"), Abrir(cartao, "2027-02") };
        var cobranca = Bank.Modulos.Cartoes.Contratos.ReferenciaCobranca.De(Guid.CreateVersion7());
        var autorizacao = AutorizacaoCartao.Aprovar(cobranca, plano, cartao, Guid.NewGuid(), AutorizacaoBandeiraId.De(Guid.NewGuid()), "A1B2C3", _banco.Relogio.Agora);
        var compra = CompraCartao.De(autorizacao, cobranca, "Pedido", plano, faturas[0], "Loja", new DateOnly(2026, 11, 24), _banco.Relogio.Agora);
        for (var n = 1; n <= 3; n++)
        {
            _banco.LancamentosFatura.Add(faturas[n - 1].Lancar(compra, n, plano.ValorDaParcela(n), _banco.Relogio.Agora));
        }

        var aVista = _banco.Comprar(cartao, _banco.CriarPj(), 50.00m).Compra;
        _banco.LancamentosFatura.Add(faturas[0].LancarAVista(aVista, _banco.Relogio.Agora));
        faturas[2].Liberar(new DateOnly(2027, 2, 8), _banco.Relogio.Agora); // a parcela 3 já paga (o adiantamento vem na US4)
        Assert.True(faturas[2].Pagar(new DateOnly(2027, 2, 9), 0m, Guid.NewGuid(), _banco.Relogio.Agora).Sucesso);
        var obter = _banco.ObterFatura();

        var primeira = (await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "2026-12"), Ct)).Valor.Lancamentos;
        var segunda = (await obter.ExecutarAsync(new ObterFaturaConsulta(pf.Id, "2027-01"), Ct)).Valor.Lancamentos;

        var parcelado = Assert.Single(primeira, l => l.Parcela is not null);
        Assert.Equal((new ParcelaDoItem(1, 3), new RestanteDoItem(100.00m, 1, 1)), (parcelado.Parcela, parcelado.Restante));
        Assert.Equal((null, null), (Assert.Single(primeira, l => l.Parcela is null).Parcela, Assert.Single(primeira, l => l.Parcela is null).Restante));
        Assert.Equal(new RestanteDoItem(0.00m, 0, 1), Assert.Single(segunda).Restante);
    }
}
