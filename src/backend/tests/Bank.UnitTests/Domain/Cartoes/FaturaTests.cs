using Bank.Modulos.Cartoes.Domain;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>Ciclo, situação, pagamento e juros (specs/014-cartao-credito-cobrancas, FR-024 a FR-028a).</summary>
public class FaturaTests
{
    private static readonly DateTimeOffset Agora = CartoesDeTeste.Agora;

    [Theory]
    [InlineData("2026-12-07", "2026-12")]
    [InlineData("2026-12-08", "2027-01")]
    [InlineData("2026-12-31", "2027-01")]
    [InlineData("2027-01-07", "2027-01")]
    [InlineData("2027-03-07", "2027-03")]
    public void Competencia_PelaDataDaCompra(string data, string competencia) =>
        Assert.Equal(competencia, CompetenciaFatura.De(Data(data)).ToString());

    [Fact]
    public void Competencia_DatasDoCiclo()
    {
        var janeiro = CompetenciaFatura.Criar("2027-01").Valor;

        Assert.Equal(Data("2026-12-08"), janeiro.Inicio);
        Assert.Equal(Data("2027-01-07"), janeiro.Fechamento);
        Assert.Equal(Data("2027-01-11"), janeiro.Vencimento); // 10/01/2027 é domingo
        Assert.Equal(Data("2026-12-10"), CompetenciaFatura.Criar("2026-12").Valor.Vencimento);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-13")]
    [InlineData("2026-1")]
    [InlineData("202612")]
    [InlineData("1999-12")]
    public void Competencia_Invalida(string? texto) =>
        Assert.Equal(CompetenciaFatura.Campo, Assert.Single(CompetenciaFatura.Criar(texto).Erros).Campo);

    [Fact]
    public void Situacao_AcompanhaAsDatas()
    {
        var (fatura, _) = FaturaComCompra(1000m);

        Assert.Equal(SituacaoFatura.Aberta, fatura.Situacao(Data("2026-12-07")));
        Assert.Equal(SituacaoFatura.Fechada, fatura.Situacao(Data("2026-12-08")));

        fatura.Liberar(Data("2026-12-08"), Agora);

        Assert.Equal(SituacaoFatura.Disponivel, fatura.Situacao(Data("2026-12-08")));
        Assert.Equal(SituacaoFatura.Disponivel, fatura.Situacao(Data("2026-12-10")));
        Assert.Equal(SituacaoFatura.Vencida, fatura.Situacao(Data("2026-12-11")));

        fatura.Pagar(Data("2026-12-11"), 15m, Guid.NewGuid(), Agora);

        Assert.Equal(SituacaoFatura.Paga, fatura.Situacao(Data("2027-12-31")));
    }

    [Fact]
    public void Lancar_SomaNoTotalECopiaOsDados()
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = CartoesDeTeste.Fatura(cartao);
        var compra = CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(10.50m), cartao, fatura).Compra;
        var outra = CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(0.01m), cartao, fatura).Compra;

        var lancamento = fatura.LancarAVista(compra, Agora);
        fatura.LancarAVista(outra, Agora);

        Assert.Equal(10.51m, fatura.Total);
        Assert.Equal(("Cafeteria Ltda", "Café Especial", 10.50m, CartoesDeTeste.Hoje), (lancamento.Estabelecimento, lancamento.Descricao, lancamento.Valor, lancamento.DataCompra));
        Assert.Equal((fatura.Id, compra.Id), (lancamento.FaturaId, lancamento.CompraId));
    }

    /// <summary>Marcador do lembrete de vencimento (specs/028-notificacoes-clientes, FR-010; T031).</summary>
    [Fact]
    public void MarcarLembreteVencimento_UmaVez_SoEmLiberadaENaoPaga()
    {
        var (fatura, _) = FaturaComCompra(10m);
        Assert.Throws<InvalidOperationException>(() => fatura.MarcarLembreteVencimento(Agora)); // não liberada
        fatura.Liberar(Data("2026-12-08"), Agora);

        fatura.MarcarLembreteVencimento(Agora);
        fatura.MarcarLembreteVencimento(Agora.AddDays(1));

        Assert.Equal(Agora, fatura.LembreteVencimentoEm);
        fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora);
        Assert.Throws<InvalidOperationException>(() => fatura.MarcarLembreteVencimento(Agora.AddDays(2))); // paga
    }

    [Fact]
    public void Lancar_RecusaCompraDeOutraFaturaEFaturaLiberada()
    {
        var (fatura, compra) = FaturaComCompra(10m);
        var outra = CartoesDeTeste.Fatura(CartoesDeTeste.Cartao());
        Assert.Throws<InvalidOperationException>(() => outra.LancarAVista(compra, Agora));

        fatura.Liberar(Data("2026-12-08"), Agora);

        Assert.Throws<InvalidOperationException>(() => fatura.LancarAVista(compra, Agora));
    }

    [Fact]
    public void Abrir_ComSequencia_APartirDe1()
    {
        var cartao = CartoesDeTeste.Cartao();
        var competencia = CompetenciaFatura.De(CartoesDeTeste.Hoje);

        Assert.Equal((short)2, Fatura.Abrir(cartao.Id, competencia, 2, Agora).Sequencia);
        Assert.Throws<ArgumentOutOfRangeException>(() => Fatura.Abrir(cartao.Id, competencia, 0, Agora));
    }

    /// <summary>Uma parcela por fatura, com o número e a quantidade (specs/026-parcelamento-compras, research R2).</summary>
    [Fact]
    public void Lancar_Parcela_SomaOValorDelaEGuardaNumeroEQuantidade()
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = CartoesDeTeste.Fatura(cartao);
        var plano = PlanoParcelamento.Criar(300.00m, 3).Valor;
        var autorizacao = AutorizacaoCartao.Aprovar(
            Bank.Modulos.Cartoes.Contratos.ReferenciaCobranca.De(Guid.NewGuid()), plano, cartao, Guid.NewGuid(),
            AutorizacaoBandeiraId.De(Guid.NewGuid()), "A1B2C3", Agora);
        var compra = CompraCartao.De(autorizacao, autorizacao.CobrancaId, "Pedido", plano, fatura, "Loja", CartoesDeTeste.Hoje, Agora);
        var seguinte = Fatura.Abrir(cartao.Id, CompetenciaFatura.De(CartoesDeTeste.Hoje).Somar(1), 1, Agora);

        var primeira = fatura.Lancar(compra, 1, 100.00m, Agora);
        var segunda = seguinte.Lancar(compra, 2, 100.00m, Agora);

        Assert.Equal((100.00m, 100.00m), (fatura.Total, seguinte.Total));
        Assert.Equal(((short)1, (short)3, fatura.Id), (primeira.NumeroParcela, primeira.QuantidadeParcelas, primeira.FaturaId));
        Assert.Equal(((short)2, (short)3, seguinte.Id, compra.Id), (segunda.NumeroParcela, segunda.QuantidadeParcelas, segunda.FaturaId, segunda.CompraId));
        Assert.Throws<ArgumentOutOfRangeException>(() => fatura.Lancar(compra, 4, 100.00m, Agora));
        Assert.Throws<ArgumentOutOfRangeException>(() => fatura.Lancar(compra, 0, 100.00m, Agora));
    }

    [Fact]
    public void Lancar_RecusaFaturaPaga()
    {
        var (fatura, compra) = FaturaComCompra(10m);
        fatura.Liberar(Data("2026-12-08"), Agora);
        fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora);

        Assert.Throws<InvalidOperationException>(() => fatura.LancarAVista(compra, Agora));
    }

    [Fact]
    public void Liberar_SoDepoisDoFechamento_EUmaVez()
    {
        var (fatura, _) = FaturaComCompra(10m);
        Assert.Throws<InvalidOperationException>(() => fatura.Liberar(Data("2026-12-07"), Agora));

        fatura.Liberar(Data("2026-12-08"), Agora);

        Assert.Equal(Data("2026-12-10"), fatura.Vencimento);
        Assert.Throws<InvalidOperationException>(() => fatura.Liberar(Data("2026-12-08"), Agora));
    }

    [Fact]
    public void Liberar_DepoisDoVencimento_VenceNoDiaDaLiberacao_SemJuros()
    {
        var (fatura, _) = FaturaComCompra(1000m);

        fatura.Liberar(Data("2026-12-15"), Agora);

        Assert.Equal(Data("2026-12-15"), fatura.Vencimento);
        Assert.Equal(SituacaoFatura.Disponivel, fatura.Situacao(Data("2026-12-15")));
        Assert.Equal(0m, fatura.CalcularPagamento(Data("2026-12-15"), 15m).Juros);
        Assert.Equal(1, fatura.CalcularPagamento(Data("2026-12-16"), 15m).DiasAtraso);
    }

    [Fact]
    public void Pagar_FechadaNaoLiberada_NaoDisponivel_DepoisDisponivelOuVencida()
    {
        var (fatura, _) = FaturaComCompra(10m);
        Assert.Equal(ErrosFatura.NaoDisponivel, Assert.Single(fatura.Pagar(Data("2026-12-08"), 15m, Guid.NewGuid(), Agora).Erros)); // fechada
        fatura.Liberar(Data("2026-12-08"), Agora);

        Assert.True(fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora).Sucesso);
        Assert.Equal(ErrosFatura.NaoDisponivel, Assert.Single(fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora).Erros)); // paga
    }

    [Fact]
    public void Pagar_Vencida_GuardaTaxaDiasJurosEValor()
    {
        var (fatura, _) = FaturaComCompra(1000m);
        fatura.Liberar(Data("2026-12-08"), Agora);
        var chave = Guid.NewGuid();

        var pagamento = fatura.Pagar(Data("2026-12-20"), 15m, chave, Agora).Valor;

        Assert.Equal((1000m, 10, 50.00m, 1050.00m), (pagamento.Total, pagamento.DiasAtraso, pagamento.Juros, pagamento.ValorAPagar));
        Assert.Equal((15m, 10, 50.00m, 1050.00m), (fatura.TaxaJurosMensal, fatura.DiasAtraso, fatura.Juros, fatura.ValorPago));
        Assert.Equal(chave, fatura.ChaveIdempotencia);
        Assert.Equal(Agora, fatura.PagaEm);
    }

    /// <summary>Adiantamento (specs/026-parcelamento-compras, US4; FR-016, FR-016a; T056).</summary>
    [Fact]
    public void Pagar_AbertaComValor_Adianta_SemJuros()
    {
        var (fatura, _) = FaturaComCompra(500m);
        var chave = Guid.NewGuid();

        var pagamento = fatura.Pagar(Data("2026-12-01"), 15m, chave, Agora).Valor;

        Assert.Equal((500m, 0, 0.00m, 500m), (pagamento.Total, pagamento.DiasAtraso, pagamento.Juros, pagamento.ValorAPagar));
        Assert.Equal((15m, 0, 0.00m, 500m, chave), (fatura.TaxaJurosMensal, fatura.DiasAtraso, fatura.Juros, fatura.ValorPago, fatura.ChaveIdempotencia));
        Assert.True(fatura.Adiantada);
        Assert.Equal(SituacaoFatura.Paga, fatura.Situacao(Data("2026-12-01")));
    }

    [Fact]
    public void Pagar_AbertaSemValor_NaoDisponivel()
    {
        var fatura = Fatura.Abrir(CartaoId.Novo(Agora), CompetenciaFatura.De(Data("2026-12-01")), 1, Agora);

        Assert.Equal(ErrosFatura.NaoDisponivel, Assert.Single(fatura.Pagar(Data("2026-12-01"), 15m, Guid.NewGuid(), Agora).Erros));
        Assert.Null(fatura.PagaEm);
    }

    [Fact]
    public void Pagar_AbertaComVencidaNoCartao_VencidaPendente()
    {
        var (fatura, _) = FaturaComCompra(500m);

        Assert.Equal(ErrosFatura.VencidaPendente, Assert.Single(fatura.Pagar(Data("2026-12-01"), 15m, Guid.NewGuid(), Agora, existeVencida: true).Erros));
        Assert.Null(fatura.PagaEm);
    }

    [Fact]
    public void Pagar_LiberadaComOutraVencida_NaoImporta()
    {
        var (fatura, _) = FaturaComCompra(500m);
        fatura.Liberar(Data("2026-12-08"), Agora);

        Assert.True(fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora, existeVencida: true).Sucesso);
        Assert.False(fatura.Adiantada);
    }

    [Fact]
    public void PodeAdiantar_ComOMotivo()
    {
        var (fatura, _) = FaturaComCompra(500m);
        var vazia = Fatura.Abrir(CartaoId.Novo(Agora), CompetenciaFatura.De(Data("2026-12-01")), 1, Agora);

        Assert.Equal(new AdiantamentoFatura(true, null), fatura.PodeAdiantar(Data("2026-12-01"), existeVencida: false));
        Assert.Equal(new AdiantamentoFatura(false, "fatura-vencida-pendente"), fatura.PodeAdiantar(Data("2026-12-01"), existeVencida: true));
        Assert.Equal(new AdiantamentoFatura(false, "sem-valor"), vazia.PodeAdiantar(Data("2026-12-01"), existeVencida: false));
        Assert.Equal(new AdiantamentoFatura(false, "nao-aberta"), fatura.PodeAdiantar(Data("2026-12-08"), existeVencida: false)); // fechada
        fatura.Liberar(Data("2026-12-08"), Agora);
        Assert.Equal(new AdiantamentoFatura(false, "nao-aberta"), fatura.PodeAdiantar(Data("2026-12-09"), existeVencida: false)); // disponível
    }

    [Fact]
    public void Adiantada_NaoVenceNemELiberada()
    {
        var (fatura, _) = FaturaComCompra(500m);
        Assert.True(fatura.Pagar(Data("2026-12-01"), 15m, Guid.NewGuid(), Agora).Sucesso);

        Assert.Equal(SituacaoFatura.Paga, fatura.Situacao(Data("2027-02-01")));
        Assert.Throws<InvalidOperationException>(() => fatura.Liberar(Data("2026-12-08"), Agora));
        Assert.Equal((0, 0.00m), (fatura.DiasAtraso, fatura.Juros));
    }

    [Theory]
    [InlineData("1000.00", "15", 10, "50.00")]
    [InlineData("299.90", "15", 1, "1.50")]
    [InlineData("299.90", "15", 0, "0.00")]
    [InlineData("1000.00", "0", 10, "0.00")]
    [InlineData("0.01", "15", 1, "0.00")]
    [InlineData("1.00", "15", 1, "0.01")] // 0,005 → meio centavo para cima
    [InlineData("100.00", "10", 7, "2.33")]
    public void Juros_SimplesPorDia(string total, string taxa, int dias, string esperado) =>
        Assert.Equal(esperado, JurosAtraso.Calcular(Decimal(total), Decimal(taxa), dias).ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Débitos, créditos e juros (specs/027-pagamento-parcial-estorno, research R2, R3; T003).</summary>
    [Fact]
    public void Total_DebitosMenosCreditos_NuncaNegativo()
    {
        var cartao = CartoesDeTeste.Cartao();
        var origem = CartoesDeTeste.Fatura(cartao);
        var compra = CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(100m), cartao, origem).Compra;
        var parcela = origem.LancarAVista(compra, Agora);
        var fatura = Seguinte(origem);
        fatura.LancarAVista(CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(50m), cartao, fatura).Compra, Agora);

        Assert.Equal((50m, 0m, 0m, 50m), (fatura.Debitos, fatura.Creditos, fatura.JurosLancados, fatura.Total));

        fatura.Registrar(LancamentoFatura.CreditoEstorno(fatura, parcela, EstornoId.Novo(Agora), Agora));

        Assert.Equal((50m, 100m, 0m), (fatura.Debitos, fatura.Creditos, fatura.Total));
    }

    [Fact]
    public void Lancar_Compra_SomaNosDebitos_JurosComecamEmZero()
    {
        var (fatura, _) = FaturaComCompra(10.50m);

        Assert.Equal((10.50m, 0m, 0m, 10.50m), (fatura.Debitos, fatura.Creditos, fatura.JurosLancados, fatura.Total));
    }

    [Fact]
    public void Registrar_SaldoAnteriorEJuros_SomamNosDebitosComOsJuros()
    {
        var (origem, _) = FaturaComCompra(1000m);
        var fatura = Seguinte(origem);

        fatura.Registrar(LancamentoFatura.SaldoAnterior(fatura, origem, 700m, 5m, CartoesDeTeste.Hoje, Agora));
        fatura.Registrar(LancamentoFatura.JurosSaldoAnterior(fatura, origem, 105m, 15m, CartoesDeTeste.Hoje, Agora));

        Assert.Equal((805m, 110m, 805m), (fatura.Debitos, fatura.JurosLancados, fatura.Total));
    }

    [Fact]
    public void Registrar_Estorno_SubtraiDosDebitos_SemPassarDoPrincipal()
    {
        var (fatura, compra) = FaturaComCompra(100m);
        var parcela = UnicoLancamento(fatura, compra);

        fatura.Registrar(LancamentoFatura.Estorno(fatura, parcela, EstornoId.Novo(Agora), Agora));

        Assert.Equal((0m, 0m, 0m), (fatura.Debitos, fatura.Creditos, fatura.Total));
        Assert.Throws<InvalidOperationException>(() => fatura.Registrar(LancamentoFatura.Estorno(fatura, parcela, EstornoId.Novo(Agora), Agora)));
    }

    [Fact]
    public void Registrar_RecusaLancamentoDeOutraFatura()
    {
        var (fatura, compra) = FaturaComCompra(100m);
        var outra = Seguinte(fatura);

        Assert.Throws<InvalidOperationException>(() => fatura.Registrar(LancamentoFatura.Estorno(outra, UnicoLancamento(fatura, compra), EstornoId.Novo(Agora), Agora)));
    }

    [Fact]
    public void Encerrar_FaturaZeradaDepoisDoFechamento_NaoPagaNemLibera_NuncaVence()
    {
        var (fatura, compra) = FaturaComCompra(100m);
        fatura.Registrar(LancamentoFatura.Estorno(fatura, UnicoLancamento(fatura, compra), EstornoId.Novo(Agora), Agora));
        Assert.Throws<InvalidOperationException>(() => fatura.Encerrar(Data("2026-12-07"), Agora)); // antes do fechamento
        Assert.Throws<InvalidOperationException>(() => fatura.Liberar(Data("2026-12-08"), Agora)); // total 0 não é liberada

        fatura.Encerrar(Data("2026-12-08"), Agora);

        Assert.Equal(Agora, fatura.EncerradaEm);
        Assert.Equal(SituacaoFatura.Encerrada, fatura.Situacao(Data("2026-12-08")));
        Assert.Equal(SituacaoFatura.Encerrada, fatura.Situacao(Data("2027-06-30")));
        Assert.Equal(ErrosFatura.NaoDisponivel, Assert.Single(fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora).Erros));
        Assert.Throws<InvalidOperationException>(() => fatura.Liberar(Data("2026-12-09"), Agora));
        Assert.Throws<InvalidOperationException>(() => fatura.Encerrar(Data("2026-12-09"), Agora));
    }

    [Fact]
    public void Encerrar_ComValor_Recusa()
    {
        var (fatura, _) = FaturaComCompra(100m);

        Assert.Throws<InvalidOperationException>(() => fatura.Encerrar(Data("2026-12-08"), Agora));
    }

    [Fact]
    public void Pagar_Total_GuardaOValorLiberado()
    {
        var (fatura, _) = FaturaComCompra(1000m);
        fatura.Liberar(Data("2026-12-08"), Agora);

        fatura.Pagar(Data("2026-12-20"), 15m, Guid.NewGuid(), Agora);

        Assert.Equal((1050.00m, 1000m), (fatura.ValorPago, fatura.ValorLiberado));
    }

    /// <summary>Pagamento parcial na fatura (specs/027-pagamento-parcial-estorno, US1; FR-001, FR-008; T018).</summary>
    [Theory]
    [InlineData("2026-12-09", "300", 0)] // disponível
    [InlineData("2026-12-14", "306", 4)] // vencida: 1.020 a pagar
    public void Pagar_Parcial_FicaPagaParcial_ComOPrincipalLiberado(string dia, string valor, int diasAtraso)
    {
        var (fatura, _) = FaturaComCompra(1000m);
        fatura.Liberar(Data("2026-12-08"), Agora);

        var pagamento = fatura.Pagar(Data(dia), 15m, Guid.NewGuid(), Agora, valor: Decimal(valor)).Valor;

        Assert.Equal(SituacaoFatura.Paga, fatura.Situacao(Data(dia)));
        Assert.True(fatura.Parcial && pagamento.Parcial);
        Assert.Equal((Decimal(valor), diasAtraso), (fatura.ValorPago!.Value, fatura.DiasAtraso!.Value));
        Assert.Equal(diasAtraso == 0 ? 300m : 286m, fatura.ValorLiberado);
        Assert.Equal(SituacaoFatura.Paga, fatura.Situacao(Data("2027-03-01"))); // nunca vence
    }

    [Fact]
    public void Pagar_Parcial_SegundoPagamentoRecusado()
    {
        var (fatura, _) = FaturaComCompra(1000m);
        fatura.Liberar(Data("2026-12-08"), Agora);
        fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora, valor: 300m);

        Assert.Equal(ErrosFatura.NaoDisponivel, Assert.Single(fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora, valor: 700m).Erros));
    }

    [Fact]
    public void Pagar_Adiantamento_SoOTotal()
    {
        var (fatura, _) = FaturaComCompra(500m);

        Assert.Equal("valor", Assert.Single(fatura.Pagar(Data("2026-12-01"), 15m, Guid.NewGuid(), Agora, valor: 499.99m).Erros).Campo);
        Assert.Null(fatura.PagaEm);
        Assert.True(fatura.Pagar(Data("2026-12-01"), 15m, Guid.NewGuid(), Agora, valor: 500m).Sucesso);
        Assert.False(fatura.Parcial);
    }

    [Fact]
    public void LancarRestante_SaldoAnteriorEJuros_NaFaturaDeDestino()
    {
        var (fatura, _) = FaturaComCompra(1000m);
        fatura.Liberar(Data("2026-12-08"), Agora);
        fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora, valor: 300m);
        var destino = Fatura.Abrir(fatura.CartaoId, fatura.CompetenciaDoRestante(Data("2026-12-09")), 1, Agora);

        var lancamentos = fatura.LancarRestante(destino, 15m, Data("2026-12-09"), Agora);

        Assert.Equal("2027-01", CompetenciaFatura.DoMes(destino.Competencia).ToString());
        Assert.Equal([(TipoLancamentoFatura.SaldoAnterior, 700m), (TipoLancamentoFatura.JurosSaldoAnterior, 105m)], lancamentos.Select(l => (l.Tipo, l.Valor)));
        Assert.Equal((805m, 105m), (destino.Total, destino.JurosLancados));
    }

    [Theory]
    [InlineData("2026-12-09", "2027-01")] // a seguinte
    [InlineData("2027-01-20", "2027-02")] // a seguinte já fechou: a do ciclo de hoje
    public void CompetenciaDoRestante_SeguinteOuCicloDeHoje(string hoje, string esperada)
    {
        var (fatura, _) = FaturaComCompra(1000m);

        Assert.Equal(esperada, fatura.CompetenciaDoRestante(Data(hoje)).ToString());
    }

    [Fact]
    public void LancarRestante_JurosQueArredondamAZero_SoOSaldo()
    {
        var (fatura, _) = FaturaComCompra(0.10m);
        fatura.Liberar(Data("2026-12-08"), Agora);
        fatura.Pagar(Data("2026-12-09"), 15m, Guid.NewGuid(), Agora, valor: 0.07m); // restante 0,03 → juros 0,0045
        var destino = Fatura.Abrir(fatura.CartaoId, fatura.CompetenciaDoRestante(Data("2026-12-09")), 1, Agora);

        Assert.Equal(TipoLancamentoFatura.SaldoAnterior, Assert.Single(fatura.LancarRestante(destino, 15m, Data("2026-12-09"), Agora)).Tipo);
    }

    private static LancamentoFatura UnicoLancamento(Fatura fatura, CompraCartao compra) => LancamentoFatura.De(compra, fatura, 1, compra.Valor, Agora);

    private static Fatura Seguinte(Fatura fatura) =>
        Fatura.Abrir(fatura.CartaoId, CompetenciaFatura.DoMes(fatura.Competencia).Somar(1), 1, Agora);

    private static (Fatura Fatura, CompraCartao Compra) FaturaComCompra(decimal valor)
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = CartoesDeTeste.Fatura(cartao);
        var compra = CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(valor), cartao, fatura).Compra;
        fatura.LancarAVista(compra, Agora);
        return (fatura, compra);
    }

    private static DateOnly Data(string texto) => DateOnly.Parse(texto, System.Globalization.CultureInfo.InvariantCulture);

    private static decimal Decimal(string texto) => decimal.Parse(texto, System.Globalization.CultureInfo.InvariantCulture);
}
