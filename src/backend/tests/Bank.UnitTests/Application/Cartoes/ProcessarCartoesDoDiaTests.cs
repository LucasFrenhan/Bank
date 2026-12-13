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

    /// <summary>Compra lançada na aprovação (spec 026, research R1): a rotina só libera, sem lançar de novo.</summary>
    [Fact]
    public async Task CompraLancadaNaAprovacao_RotinaSoLibera()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var pagamentos = _banco.PagamentosCartoes();
        var informados = pagamentos.ValidarDados("LUCAS", dados.Numero.Valor, cartao.Validade.ToString(), dados.Cvv.Valor).Valor;
        await _banco.IniciarAsync(Ct);
        await pagamentos.AutorizarAsync(
            new(pf.Id, informados, Bank.Modulos.Cartoes.Contratos.ReferenciaCobranca.Novo(CartoesDeTeste.Agora), 10m, "Café", "Cafeteria Ltda", Guid.NewGuid()), Ct);
        await _banco.ConfirmarAsync(Ct);

        Assert.Equal(ResumoProcessamentoCartoes.Vazio, await ProcessarAsync(2026, 11, 25));
        Assert.Equal(new ResumoProcessamentoCartoes(0, 1, 0, LembretesEnviados: 1), await ProcessarAsync(2026, 12, 8));
        Assert.Equal((10m, 1), (_banco.Faturas.Single().Total, _banco.LancamentosFatura.Count));
    }

    /// <summary>
    /// Adiantada e sequência 2 na mesma competência (specs/026-parcelamento-compras, US4 cenário 3; FR-018, FR-019; T058):
    /// a rotina não libera nem avisa a adiantada; a de sequência 2 fecha, é liberada, vence com juros e é avisada com o próprio id.
    /// </summary>
    [Fact]
    public async Task Adiantada_IgnoradaPelaRotina_ESequencia2SegueOCiclo()
    {
        var pj = _banco.CriarPj();
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        var adiantada = Lancar(_banco.Comprar(cartao, pj, 500m).Compra);
        var pagamento = await _banco.PagarFatura().ExecutarAsync(
            new Bank.Modulos.Cartoes.Application.Faturas.PagarFaturaComando(pf.Id, "2026-12", Guid.NewGuid().ToString()), Ct);
        Assert.True(pagamento.Valor.Adiantada);
        var segunda = Lancar(_banco.Comprar(cartao, pj, 80m).Compra);
        _banco.Saida.Eventos.Clear();

        Assert.Equal(new ResumoProcessamentoCartoes(0, 1, 0, LembretesEnviados: 1), await ProcessarAsync(2026, 12, 8));
        var vencimento = await ProcessarAsync(2026, 12, 15);

        Assert.Equal((2, 1), (segunda.Sequencia, vencimento.InadimplenciasAvisadas));
        Assert.Equal((SituacaoFatura.Paga, (DateTimeOffset?)null, (DateTimeOffset?)null), (adiantada.Situacao(new DateOnly(2026, 12, 15)), adiantada.LiberadaEm, adiantada.InadimplenciaAvisadaEm));
        Assert.Equal(SituacaoFatura.Vencida, segunda.Situacao(new DateOnly(2026, 12, 15)));
        Assert.True(segunda.CalcularPagamento(new DateOnly(2026, 12, 15), _banco.Opcoes.JurosAtrasoMensalPercentual).Juros > 0);
        // A liberação e o lembrete também gravam eventos (specs/028-notificacoes-clientes); o aviso à bandeira é um só.
        var evento = Assert.Single(_banco.Saida.Eventos, e => e.Tipo == "cartoes.fatura-vencida");
        Assert.Equal(segunda.Id.Valor, System.Text.Json.JsonDocument.Parse(evento.Payload).RootElement.GetProperty("faturaId").GetGuid());

        Fatura Lancar(CompraCartao compra)
        {
            var fatura = _banco.Faturas.Single(f => f.Id == compra.FaturaId);
            _banco.LancamentosFatura.Add(fatura.LancarAVista(compra, _banco.Relogio.Agora));
            return fatura;
        }
    }

    [Fact]
    public async Task FaturaFechada_LancaELibera()
    {
        var pj = _banco.CriarPj();
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, pj, 10m);

        Assert.Equal(new ResumoProcessamentoCartoes(1, 1, 0, LembretesEnviados: 1), await ProcessarAsync(2026, 12, 8));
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

        Assert.Equal(new ResumoProcessamentoCartoes(1, 1, 1, LembretesEnviados: 1), await ProcessarAsync(2026, 12, 8));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.processamento.falhas" && m.Tags["etapa"] == "lancamento");
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.processamento.execucoes" && m.Tags["resultado"] == "com-falhas");
        Assert.Contains(_logger.Registros, r => r.Nivel == LogLevel.Error);

        _banco.FalharAoBloquear = null;
        Assert.Equal(new ResumoProcessamentoCartoes(1, 1, 0, LembretesEnviados: 1), await ProcessarAsync(2026, 12, 8));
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

    /// <summary>Apuração na liberação (specs/027-pagamento-parcial-estorno, FR-016, FR-018a; research R3, R4; T057).</summary>
    [Fact]
    public async Task CreditoMenorQueOsDebitos_LiberaOCreditoUsado_ELiberaAFatura()
    {
        var (_, cartao, _) = _banco.CriarPfComCartao();
        var compra = _banco.Comprar(cartao, _banco.CriarPj(), 100m).Compra; // 24/11, lançada pela rotina
        var fatura = _banco.Faturas.Single(f => f.Id == compra.FaturaId);
        CenarioEstorno.Creditar(_banco, cartao, fatura, 30m);

        Assert.Equal(new ResumoProcessamentoCartoes(1, 1, 0, LembretesEnviados: 1), await ProcessarAsync(2026, 12, 8));

        Assert.Equal((70m, SituacaoFatura.Disponivel), (fatura.Total, fatura.Situacao(new DateOnly(2026, 12, 8))));
        // Mais a liberação e o lembrete da fatura (specs/028-notificacoes-clientes).
        var evento = Assert.Single(_banco.Saida.Eventos, e => e.Tipo == "cartoes.limite-liberado");
        var corpo = System.Text.Json.JsonDocument.Parse(evento.Payload).RootElement;
        Assert.Equal((fatura.Id.Valor, 30m), (corpo.GetProperty("liberacaoId").GetGuid(), corpo.GetProperty("valor").GetDecimal()));
    }

    /// <summary>FR-017: a fatura zerada pelo crédito é encerrada, a sobra vai para a seguinte e não reaparece no dia seguinte.</summary>
    [Fact]
    public async Task FaturaZerada_Encerrada_SobraNaSeguinte_NaoReaparece()
    {
        var (_, cartao, _) = _banco.CriarPfComCartao();
        var compra = _banco.Comprar(cartao, _banco.CriarPj(), 100m).Compra;
        var fatura = _banco.Faturas.Single(f => f.Id == compra.FaturaId);
        CenarioEstorno.Creditar(_banco, cartao, fatura, 150m);

        Assert.Equal(new ResumoProcessamentoCartoes(1, 0, 0, FaturasEncerradas: 1), await ProcessarAsync(2026, 12, 8));

        Assert.Equal((SituacaoFatura.Encerrada, 0m), (fatura.Situacao(new DateOnly(2026, 12, 8)), fatura.Total));
        Assert.Null(fatura.LiberadaEm);
        var seguinte = _banco.Faturas.Single(f => f.Competencia == new DateOnly(2027, 1, 1));
        Assert.Equal(50m, seguinte.Creditos);
        Assert.Single(_banco.LancamentosFatura, l => l.Tipo == TipoLancamentoFatura.CreditoTransferido && l.FaturaId == fatura.Id);
        Assert.Equal(100m, System.Text.Json.JsonDocument.Parse(Assert.Single(_banco.Saida.Eventos).Payload).RootElement.GetProperty("valor").GetDecimal());

        Assert.Equal(ResumoProcessamentoCartoes.Vazio, await ProcessarAsync(2026, 12, 9));
        Assert.Single(_banco.Saida.Eventos);
    }

    // Lembrete de vencimento e fatura liberada (specs/028-notificacoes-clientes, US4; FR-009, FR-010; research R4; T032).
    // A fatura de dezembro fecha em 07/12 e vence em 10/12: liberada em 08/12, faltam 2 dias corridos.

    [Fact]
    public async Task Liberacao_GravaFaturaLiberada_ELembreteNaMesmaRodada()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, _banco.CriarPj(), 123.45m);

        Assert.Equal(new ResumoProcessamentoCartoes(1, 1, 0, LembretesEnviados: 1), await ProcessarAsync(2026, 12, 8));

        var fatura = _banco.Faturas.Single();
        Assert.NotNull(fatura.LembreteVencimentoEm);
        foreach (var tipo in new[] { "cartoes.fatura-liberada", "cartoes.lembrete-vencimento-gerado" })
        {
            var evento = Assert.Single(_banco.Saida.Eventos, e => e.Tipo == tipo);
            var corpo = System.Text.Json.JsonDocument.Parse(evento.Payload).RootElement;
            Assert.Equal((fatura.Id.Valor, cartao.Id.Valor, pf.Id.Valor), (corpo.GetProperty("faturaId").GetGuid(), corpo.GetProperty("cartaoId").GetGuid(), corpo.GetProperty("titularUsuarioId").GetGuid()));
            Assert.Equal((cartao.UltimosDigitos, "2026-12", 123.45m, "BRL", "2026-12-10"),
                (corpo.GetProperty("ultimosDigitosCartao").GetString(), corpo.GetProperty("competencia").GetString(), corpo.GetProperty("valor").GetDecimal(),
                 corpo.GetProperty("moeda").GetString(), corpo.GetProperty("vencimento").GetString()));
            Assert.Equal(evento.Id.Valor, corpo.GetProperty("eventoId").GetGuid());
        }

        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cartoes.lembretes-vencimento" && m.Valor == 1);
    }

    [Fact]
    public async Task Lembrete_UmaVezSo_MesmoComRotinaRepetida()
    {
        _banco.Opcoes.AntecedenciaLembreteDias = 1;
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, _banco.CriarPj(), 10m);

        Assert.Equal(new ResumoProcessamentoCartoes(1, 1, 0), await ProcessarAsync(2026, 12, 8)); // faltam 2 dias
        Assert.Null(_banco.Faturas.Single().LembreteVencimentoEm);

        // Só o lembrete pendente já tira a rotina do "nada a fazer".
        Assert.Equal(new ResumoProcessamentoCartoes(0, 0, 0, LembretesEnviados: 1), await ProcessarAsync(2026, 12, 9)); // falta 1 dia
        Assert.Equal(ResumoProcessamentoCartoes.Vazio, await ProcessarAsync(2026, 12, 9));
        Assert.Equal(ResumoProcessamentoCartoes.Vazio, await ProcessarAsync(2026, 12, 10));
        Assert.Single(_banco.Saida.Eventos, e => e.Tipo == "cartoes.lembrete-vencimento-gerado");
    }

    [Theory]
    [InlineData(1, 8, 0)] // faltam 2 dias, antecedência 1
    [InlineData(2, 8, 1)] // faltam 2 dias, antecedência 2: o limite entra
    [InlineData(5, 8, 1)] // antecedência configurada em 5
    [InlineData(1, 10, 1)] // dia do vencimento: faltam 0 dias
    [InlineData(1, 11, 0)] // vencida: não há lembrete
    public async Task Lembrete_PelaJanelaDeAntecedencia(int antecedencia, int dia, int lembretes)
    {
        _banco.Opcoes.AntecedenciaLembreteDias = 1;
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, _banco.CriarPj(), 10m);
        await ProcessarAsync(2026, 12, 7); // nada: ainda não fechou
        _banco.Opcoes.AntecedenciaLembreteDias = dia == 8 ? antecedencia : 1;
        if (dia != 8)
        {
            await ProcessarAsync(2026, 12, 8);
            Assert.Null(_banco.Faturas.Single().LembreteVencimentoEm);
            _banco.Opcoes.AntecedenciaLembreteDias = antecedencia;
        }

        var resumo = await ProcessarAsync(2026, 12, dia);

        Assert.Equal(lembretes, resumo.LembretesEnviados);
        Assert.Equal(lembretes, _banco.Saida.Eventos.Count(e => e.Tipo == "cartoes.lembrete-vencimento-gerado"));
    }

    /// <summary>Janeiro/2027: fecha em 07/01 e vence em 11/01 (10/01 é domingo); liberada em 08/01, faltam 3 dias.</summary>
    [Theory]
    [InlineData(3, 1)] // padrão: 3 dias entram
    [InlineData(2, 0)] // faltam 3, antecedência 2: um dia além da janela
    public async Task Lembrete_TresDiasAntes_PeloPadrao(int antecedencia, int lembretes)
    {
        _banco.Opcoes.AntecedenciaLembreteDias = antecedencia;
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.Zero);
        _banco.Comprar(cartao, _banco.CriarPj(), 10m);

        var resumo = await ProcessarAsync(2027, 1, 8);

        Assert.Equal((1, lembretes), (resumo.FaturasLiberadas, resumo.LembretesEnviados));
        Assert.Equal(new DateOnly(2027, 1, 11), _banco.Faturas.Single().Vencimento);
    }

    [Fact]
    public async Task FaturaPagaAntesDaJanela_SemLembrete()
    {
        _banco.Opcoes.AntecedenciaLembreteDias = 1;
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        _banco.Comprar(cartao, _banco.CriarPj(), 10m);
        await ProcessarAsync(2026, 12, 8);
        var pagamento = await _banco.PagarFatura().ExecutarAsync(
            new Bank.Modulos.Cartoes.Application.Faturas.PagarFaturaComando(pf.Id, "2026-12", Guid.NewGuid().ToString()), Ct);
        Assert.True(pagamento.Sucesso);

        Assert.Equal(ResumoProcessamentoCartoes.Vazio, await ProcessarAsync(2026, 12, 9));
        Assert.DoesNotContain(_banco.Saida.Eventos, e => e.Tipo == "cartoes.lembrete-vencimento-gerado");
    }

    [Fact]
    public async Task FaturaEncerradaOuAdiantada_SemFaturaLiberada()
    {
        var pj = _banco.CriarPj();
        var (_, encerrada, _) = _banco.CriarPfComCartao();
        var compra = _banco.Comprar(encerrada, pj, 100m).Compra;
        CenarioEstorno.Creditar(_banco, encerrada, _banco.Faturas.Single(f => f.Id == compra.FaturaId), 150m);

        await ProcessarAsync(2026, 12, 8);

        Assert.DoesNotContain(_banco.Saida.Eventos, e => e.Tipo is "cartoes.fatura-liberada" or "cartoes.lembrete-vencimento-gerado");
    }
}
