using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>
/// Contrato de pagamento de Cartões (specs/021-modulo-cartoes, US2; FR-006, FR-007, FR-009, FR-010; research R4 a R6,
/// R8, R11): validação, pagamento aprovado por chave, decisão da bandeira com autorização, limite e compra, métrica
/// e catálogo de bandeiras. Os casos vêm da decisão que estava em <c>PagarCobrancaTests</c> (spec 014, US3).
/// </summary>
public sealed class PagamentosCartoesTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private PagamentosCartoes Pagamentos() => _banco.PagamentosCartoes();

    private DadosCartaoInformados Dados(Cartao cartao, DadosDerivados dados, string? numero = null, string? validade = null, string? cvv = null) =>
        Pagamentos().ValidarDados("LUCAS", numero ?? dados.Numero.Valor, validade ?? cartao.Validade.ToString(), cvv ?? dados.Cvv.Valor).Valor;

    private static PedidoAutorizacao Pedido(UsuarioId pagador, DadosCartaoInformados dados, decimal valor = 299.90m, Guid? chave = null, int parcelas = 1) =>
        new(pagador, dados, ReferenciaCobranca.Novo(CartoesDeTeste.Agora), valor, "Café", "Cafeteria Ltda", chave ?? Guid.NewGuid(), parcelas);

    /// <summary>Autoriza dentro de uma unidade de trabalho e confirma, como faz quem chama.</summary>
    private async Task<DecisaoBandeira> AutorizarAsync(PedidoAutorizacao pedido)
    {
        await _banco.IniciarAsync(Ct);
        var decisao = await Pagamentos().AutorizarAsync(pedido, Ct);
        await _banco.ConfirmarAsync(Ct);
        return decisao;
    }

    [Fact]
    public void ValidarDados_AcumulaNaOrdem()
    {
        var resultado = Pagamentos().ValidarDados(" ", "1", "99", "1");

        Assert.Equal(["nomeTitularCartao", "numeroCartao", "validade", "cvv"], resultado.Erros.Select(e => e.Campo));
        Assert.Equal("Informe o nome do titular do cartão.", resultado.Erros[0].Mensagem);
    }

    [Fact]
    public void ValidarDados_CartaoVencido_NoDiaDeBrasilia()
    {
        var (_, cartao, dados) = _banco.CriarPfComCartao();
        _banco.Relogio.Agora = new DateTimeOffset(2031, 12, 1, 3, 0, 0, TimeSpan.Zero); // 00:00 de Brasília

        var erro = Assert.Single(Pagamentos().ValidarDados("LUCAS", dados.Numero.Valor, cartao.Validade.ToString(), dados.Cvv.Valor).Erros);

        Assert.Equal(("validade", "O cartão está vencido."), (erro.Campo, erro.Mensagem));
    }

    [Fact]
    public async Task AutorizarAsync_SemUnidadeIniciada_Lanca()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Pagamentos().AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)), Ct));
        Assert.Empty(_banco.Autorizacoes);
    }

    [Fact]
    public async Task Aprovacao_ConsomeLimite_CriaAutorizacaoECompraNaFaturaDoCiclo()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var pedido = Pedido(pf.Id, Dados(cartao, dados));

        var decisao = await AutorizarAsync(pedido);

        Assert.Equal((ResultadoDecisao.Aprovada, (MotivoRecusa?)null, "001", dados.Numero.UltimosDigitos), (decisao.Resultado, decisao.Motivo, decisao.CodigoBandeira, decisao.UltimosDigitos));
        Assert.Equal((cartao.Id.Valor, CartoesDeTeste.Hoje, CartoesDeTeste.Agora), (decisao.CartaoId, decisao.DataCompra, decisao.Em));
        Assert.Matches("^[A-Z0-9]{6}$", decisao.CodigoAutorizacao);
        Assert.Equal(4700.10m, cartao.LimiteDisponivelInformado);

        var autorizacao = Assert.Single(_banco.Autorizacoes);
        Assert.Equal((ResultadoAutorizacao.Aprovada, pedido.Cobranca, decisao.CodigoAutorizacao), (autorizacao.Resultado, autorizacao.CobrancaId, autorizacao.CodigoAutorizacao));
        var compra = Assert.Single(_banco.Compras);
        Assert.Equal((pedido.Cobranca, autorizacao.Id, "Café", "Cafeteria Ltda", 299.90m), (compra.CobrancaId, compra.AutorizacaoId, compra.Descricao, compra.Estabelecimento, compra.Valor));
        Assert.Equal(new DateOnly(2026, 12, 1), Assert.Single(_banco.Faturas).Competencia);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.autorizacoes" && m.Tags["resultado"] == "aprovada" && m.Tags["bandeira"] == "001");
    }

    [Fact]
    public async Task FaturaDoCicloJaLiberada_CompraVaiParaOCicloSeguinte()
    {
        var pj = _banco.CriarPj();
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var anterior = _banco.Comprar(cartao, pj, 1m);
        _banco.Faturas[0].LancarAVista(anterior.Compra, _banco.Relogio.Agora);
        _banco.Faturas[0].Liberar(new DateOnly(2026, 12, 8), _banco.Relogio.Agora);

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados))); // relógio ainda em 24/11

        var compra = _banco.Compras[^1];
        Assert.Equal((new DateOnly(2026, 12, 8), CartoesDeTeste.Agora), (compra.DataCompra, compra.AutorizadaEm));
        Assert.Equal(new DateOnly(2026, 12, 8), decisao.DataCompra);
        Assert.Equal(new DateOnly(2027, 1, 1), _banco.Faturas[^1].Competencia);
    }

    [Fact]
    public void ValidarParcelas_NulaEhAVista_ForaDaRegraNoCampoParcelas()
    {
        Assert.Equal(1, Pagamentos().ValidarParcelas(10m, null).Valor);
        Assert.Equal(12, Pagamentos().ValidarParcelas(360m, 12).Valor);

        var erro = Assert.Single(Pagamentos().ValidarParcelas(50m, 2).Erros);
        Assert.Equal(("parcelas", "Neste valor, o máximo é 1 parcela(s) de pelo menos R$ 30,00."), (erro.Campo, erro.Mensagem));
        Assert.Equal("Escolha de 1 a 24 parcelas.", Assert.Single(Pagamentos().ValidarParcelas(1000m, 25).Erros).Mensagem);
    }

    /// <summary>US1 (specs/026-parcelamento-compras, FR-008, FR-009): total e quantidade na bandeira, uma parcela por competência.</summary>
    [Fact]
    public async Task Parcelada_3x_PedeTotalEParcelasELancaTresCompetencias()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados), 300.00m, parcelas: 3));

        var pedido = Assert.Single(_banco.BandeiraExterna.Pedidos.OfType<PedidoAutorizacaoBandeira>());
        Assert.Equal((300.00m, 3), (pedido.Valor, pedido.Parcelas));
        Assert.Equal((3, 300.00m), (decisao.Parcelas, decisao.Total));
        Assert.Equal(
            [(new DateOnly(2026, 12, 1), 100.00m), (new DateOnly(2027, 1, 1), 100.00m), (new DateOnly(2027, 2, 1), 100.00m)],
            _banco.Faturas.OrderBy(f => f.Competencia).Select(f => (f.Competencia, f.Total)));
        Assert.Equal([1, 2, 3], _banco.LancamentosFatura.Select(l => (int)l.NumeroParcela).Order());
        Assert.All(_banco.LancamentosFatura, l => Assert.Equal(3, l.QuantidadeParcelas));
        var compra = Assert.Single(_banco.Compras);
        Assert.Equal((3, 300.00m, _banco.Faturas.Single(f => f.Competencia == new DateOnly(2026, 12, 1)).Id), (compra.Parcelas, compra.Total, compra.FaturaId));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cartoes.compras_parceladas" && m.Tags["parcelas"] == "3" && m.Tags["com_juros"] == "False");
    }

    [Fact]
    public async Task Parcelada_14x_PedeOTotalComJurosEOEventoLevaOTotal()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados), 1000.00m, parcelas: 14));

        var pedido = Assert.Single(_banco.BandeiraExterna.Pedidos.OfType<PedidoAutorizacaoBandeira>());
        Assert.Equal((1040.00m, 14), (pedido.Valor, pedido.Parcelas));
        Assert.Equal((14, 1040.00m), (decisao.Parcelas, decisao.Total));
        Assert.Equal(14, _banco.Faturas.Count);
        Assert.Equal(1040.00m, _banco.Faturas.Sum(f => f.Total));
        Assert.Equal(74.36m, _banco.LancamentosFatura.Single(l => l.NumeroParcela == 1).Valor);
        var evento = Assert.Single(_banco.Saida.Eventos);
        Assert.Contains("\"valor\":1040.00", evento.Payload, StringComparison.Ordinal);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cartoes.compras_parceladas" && m.Tags["parcelas"] == "14" && m.Tags["com_juros"] == "True");
    }

    [Fact]
    public async Task Parcelada_LogDoLancamentoSemDadosDoCartao()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var logger = new LoggerCapturado<PagamentosCartoes>();
        var pagamentos = new PagamentosCartoes(
            _banco, _banco, _banco.Dados, _banco.BandeiraExterna, _banco.Saida, _banco.Calendario, _banco.Relogio, _banco.MetricasCartoes, logger);

        await _banco.IniciarAsync(Ct);
        await pagamentos.AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados), 300.00m, parcelas: 3), Ct);
        await _banco.ConfirmarAsync(Ct);

        var registro = Assert.Single(logger.Registros, r => r.Mensagem.Contains("parcela(s)", StringComparison.Ordinal));
        Assert.Contains("3 parcela(s), total 300", registro.Mensagem, StringComparison.Ordinal);
        Assert.DoesNotContain(dados.Numero.Valor, registro.Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ParcelasInvalidasParaOValor_Lanca()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        await _banco.IniciarAsync(Ct);

        await Assert.ThrowsAsync<ArgumentException>(() => Pagamentos().AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados), 50m, parcelas: 2), Ct));
        Assert.Empty(_banco.BandeiraExterna.Pedidos.OfType<PedidoAutorizacaoBandeira>());
    }

    [Fact]
    public async Task Recusada_DecisaoLevaParcelasETotal()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados, cvv: "999"), 1000.00m, parcelas: 14));

        Assert.Equal((ResultadoDecisao.Recusada, 14, 1040.00m), (decisao.Resultado, decisao.Parcelas, decisao.Total));
        Assert.Equal((14, 1040.00m), (_banco.Autorizacoes[0].Parcelas, _banco.Autorizacoes[0].Total));
    }

    [Fact]
    public async Task AprovadoPorChave_DevolveAsParcelasAprovadas()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var chave = Guid.NewGuid();
        await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados), 300.00m, chave, parcelas: 3));

        var aprovado = await Pagamentos().ObterAprovadoPorChaveAsync(pf.Id, chave, Dados(cartao, dados), Ct);

        Assert.Equal((3, 300.00m), (aprovado!.Parcelas, aprovado.Total));
    }

    /// <summary>Desde a spec 026 (research R1) a compra é lançada na aprovação, na mesma unidade de trabalho.</summary>
    [Fact]
    public async Task Aprovacao_AVista_JaLancaNaFaturaEAtualizaOTotal()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        await _banco.IniciarAsync(Ct);
        await Pagamentos().AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)), Ct);
        Assert.Empty(_banco.LancamentosFatura); // nada gravado antes da confirmação
        await _banco.ConfirmarAsync(Ct);

        var fatura = Assert.Single(_banco.Faturas);
        var lancamento = Assert.Single(_banco.LancamentosFatura);
        Assert.Equal((299.90m, (short)1), (fatura.Total, fatura.Sequencia));
        Assert.Equal((fatura.Id, _banco.Compras[0].Id, 299.90m, (short)1, (short)1),
            (lancamento.FaturaId, lancamento.CompraId, lancamento.Valor, lancamento.NumeroParcela, lancamento.QuantidadeParcelas));
    }

    [Fact]
    public async Task Recusa_NaoLancaNada()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados, cvv: "999")));

        Assert.Equal(ResultadoDecisao.Recusada, decisao.Resultado);
        Assert.Empty(_banco.LancamentosFatura);
        Assert.Empty(_banco.Faturas);
    }

    [Fact]
    public async Task CompraDepoisDoFechamento_LancadaNaCompetenciaSeguinte()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 9, 15, 0, 0, TimeSpan.Zero);

        await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)));

        var fatura = Assert.Single(_banco.Faturas);
        Assert.Equal((new DateOnly(2027, 1, 1), 299.90m), (fatura.Competencia, fatura.Total));
        Assert.Equal(fatura.Id, Assert.Single(_banco.LancamentosFatura).FaturaId);
    }

    [Fact]
    public async Task DadosErrados_OuSemCartao_RecusaSemCartao_ComBandeiraDoNumeroInformado()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var semCartao = _banco.CriarPf();
        var pedidos = new[]
        {
            Pedido(pf.Id, Dados(cartao, dados, cvv: "999")),
            Pedido(pf.Id, Dados(cartao, dados, numero: CartoesDeTeste.Numero.Valor)),
            Pedido(pf.Id, Dados(cartao, dados, validade: "12/99")),
            Pedido(semCartao.Id, Dados(cartao, dados)),
        };

        foreach (var pedido in pedidos)
        {
            var decisao = await AutorizarAsync(pedido);
            Assert.Equal((ResultadoDecisao.Recusada, MotivoRecusa.CartaoNaoAutorizado, null, null), (decisao.Resultado, decisao.Motivo, decisao.CodigoAutorizacao, decisao.CartaoId));
        }

        Assert.Equal(4, _banco.Autorizacoes.Count);
        Assert.All(_banco.Autorizacoes, a => Assert.Equal((MotivoRecusa.CartaoNaoAutorizado, null, "001"), (a.Motivo, a.CartaoId, a.CodigoBandeira)));
        Assert.Empty(_banco.Compras);
        Assert.Equal(5000m, cartao.LimiteDisponivelInformado);
    }

    [Fact]
    public async Task NumeroDeBandeiraDesconhecida_RecusaSemBandeira()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados, numero: NumeroCartao.DePrefixo("300000123456789").Valor)));

        Assert.Equal((MotivoRecusa.CartaoNaoAutorizado, null), (decisao.Motivo, decisao.CodigoBandeira));
        Assert.Null(Assert.Single(_banco.Autorizacoes).CodigoBandeira);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.autorizacoes" && m.Tags["resultado"] == "cartao-nao-autorizado" && m.Tags["bandeira"] == "nenhuma");
    }

    [Fact]
    public async Task LimiteInsuficiente_Recusa_ENaoAbreFatura()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao(limite: 100m);

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados), 100.01m));

        Assert.Equal(MotivoRecusa.LimiteInsuficiente, decisao.Motivo);
        Assert.Empty(_banco.Faturas);
        Assert.Equal(cartao.Id, Assert.Single(_banco.Autorizacoes).CartaoId);
        Assert.Equal(100m, cartao.LimiteDisponivelInformado);
        Assert.Contains(_banco.Medicoes, m => m.Tags.GetValueOrDefault("resultado") == "limite-cartao-insuficiente");
    }

    [Fact]
    public async Task Inadimplencia_NaBandeira_RecusaComoFaturaVencida_AntesDoLimite()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao(limite: 100m);
        var naBandeira = _banco.BandeiraExterna.Do(cartao.CartaoBandeiraId)!;
        naBandeira.Utilizado = 100m;
        naBandeira.Inadimplente = true;

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)));

        Assert.Equal(MotivoRecusa.FaturaVencida, decisao.Motivo);
    }

    [Fact]
    public async Task ObterAprovadoPorChave_DevolveOPagamento_EDizSeOsDadosConferem()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var chave = Guid.NewGuid();
        var pedido = Pedido(pf.Id, Dados(cartao, dados), chave: chave);
        var decisao = await AutorizarAsync(pedido);

        var aprovado = await Pagamentos().ObterAprovadoPorChaveAsync(pf.Id, chave, Dados(cartao, dados), Ct);

        Assert.NotNull(aprovado);
        Assert.Equal(
            new PagamentoAprovadoCartao(pedido.Cobranca, 299.90m, "001", dados.Numero.UltimosDigitos, decisao.CodigoAutorizacao!, "Cafeteria Ltda", decisao.Em, true, 1, 299.90m),
            aprovado);
        Assert.False((await Pagamentos().ObterAprovadoPorChaveAsync(pf.Id, chave, Dados(cartao, dados, cvv: "999"), Ct))!.DadosConferem);
        Assert.Null(await Pagamentos().ObterAprovadoPorChaveAsync(pf.Id, Guid.NewGuid(), Dados(cartao, dados), Ct));
    }

    [Fact]
    public void DadosInformados_TextoMascarado()
    {
        var (_, cartao, dados) = _banco.CriarPfComCartao();

        var texto = Dados(cartao, dados).ToString();

        Assert.DoesNotContain(dados.Numero.Valor, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(cartao.Validade.ToString(), texto, StringComparison.Ordinal);
        Assert.DoesNotContain(dados.Cvv.Valor, texto, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("001", "Visa")]
    [InlineData("002", "Mastercard")]
    public void ConsultasCartoes_BandeiraDoCatalogo(string codigo, string nome) =>
        Assert.Equal(new BandeiraResposta(codigo, nome), _banco.Bandeiras.ObterBandeira(codigo));

    [Fact]
    public void ConsultasCartoes_CodigoInexistente_Nulo() => Assert.Null(_banco.Bandeiras.ObterBandeira("999"));

    // Aprovação com o cartão do titular (specs/028-notificacoes-clientes, US5; R7; contrato 1.3.0; T061).

    private static PedidoAutorizacaoTitular PedidoTitular(UsuarioId pagador, decimal valor = 299.90m, Guid? chave = null, int parcelas = 1) =>
        new(pagador, ReferenciaCobranca.Novo(CartoesDeTeste.Agora), valor, "Café", "Cafeteria Ltda", chave ?? Guid.NewGuid(), parcelas);

    private async Task<DecisaoBandeira> AutorizarTitularAsync(PedidoAutorizacaoTitular pedido)
    {
        await _banco.IniciarAsync(Ct);
        var decisao = await Pagamentos().AutorizarComCartaoDoTitularAsync(pedido, Ct);
        await _banco.ConfirmarAsync(Ct);
        return decisao;
    }

    [Fact]
    public async Task Titular_SemUnidadeIniciada_Lanca()
    {
        var (pf, _, _) = _banco.CriarPfComCartao();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Pagamentos().AutorizarComCartaoDoTitularAsync(PedidoTitular(pf.Id), Ct));
    }

    [Fact]
    public async Task Titular_SemCartao_RecusaLocal_SemBandeira()
    {
        var pf = _banco.CriarPf();

        var decisao = await AutorizarTitularAsync(PedidoTitular(pf.Id));

        Assert.Equal((ResultadoDecisao.Recusada, (MotivoRecusa?)MotivoRecusa.SemCartao, (Guid?)null), (decisao.Resultado, decisao.Motivo, decisao.CartaoId));
        Assert.Empty(_banco.BandeiraExterna.Pedidos);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.autorizacoes" && m.Tags["resultado"] == "sem-cartao-credito" && m.Tags["origem"] == "aprovacao");
    }

    [Fact]
    public async Task Titular_PendenteDeRegistro_RecusaLocal_SemBandeira()
    {
        var (pf, _, dados) = _banco.CriarPfComCartao(ativo: false);

        var decisao = await AutorizarTitularAsync(PedidoTitular(pf.Id));

        Assert.Equal((MotivoRecusa?)MotivoRecusa.CartaoPendenteRegistro, decisao.Motivo);
        Assert.Equal(dados.Numero.UltimosDigitos, decisao.UltimosDigitos);
        Assert.Empty(_banco.BandeiraExterna.Pedidos);
        Assert.Equal(MotivoRecusa.CartaoPendenteRegistro, Assert.Single(_banco.Autorizacoes).Motivo);
    }

    [Fact]
    public async Task Titular_Vencido_RecusaLocal_SemBandeira()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        _banco.Relogio.Agora = new DateTimeOffset(cartao.Validade.Ano, cartao.Validade.Mes, 1, 3, 0, 0, TimeSpan.Zero).AddMonths(1);

        var decisao = await AutorizarTitularAsync(PedidoTitular(pf.Id));

        Assert.Equal(((MotivoRecusa?)MotivoRecusa.CartaoVencido, (Guid?)null), (decisao.Motivo, decisao.CartaoId));
        Assert.Empty(_banco.BandeiraExterna.Pedidos);
    }

    [Fact]
    public async Task Titular_Ativo_MesmoPedidoABandeira_CompraEParcelas()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var chave = Guid.NewGuid();

        var decisao = await AutorizarTitularAsync(PedidoTitular(pf.Id, 300m, chave, parcelas: 3));

        Assert.Equal((ResultadoDecisao.Aprovada, cartao.Id.Valor, 3), (decisao.Resultado, decisao.CartaoId, decisao.Parcelas));
        var pedido = Assert.IsType<PedidoAutorizacaoBandeira>(Assert.Single(_banco.BandeiraExterna.Pedidos));
        Assert.Equal(
            (PagamentosCartoes.ChaveNaBandeira(pf.Id, chave), dados.Numero.Valor, cartao.Validade.ToString(), decisao.Total, "Cafeteria Ltda", 3),
            (pedido.ChaveIdempotencia, pedido.Numero.Valor, pedido.Validade, pedido.Valor, pedido.Estabelecimento, pedido.Parcelas));
        Assert.Single(_banco.Compras);
        Assert.Equal(3, _banco.LancamentosFatura.Count);
        Assert.Contains(_banco.Saida.Eventos, e => e.Tipo == "cartoes.compra-registrada");
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.autorizacoes" && m.Tags["resultado"] == "aprovada" && m.Tags["origem"] == "aprovacao");

        var aprovado = await Pagamentos().ObterAprovadoDoTitularPorChaveAsync(pf.Id, chave, Ct);
        Assert.Equal((true, 3, decisao.Total), (aprovado!.DadosConferem, aprovado.Parcelas, aprovado.Total));
        Assert.Null(await Pagamentos().ObterAprovadoDoTitularPorChaveAsync(pf.Id, Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task PorLink_MetricaComOrigemLink()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)));

        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.autorizacoes" && m.Tags["origem"] == "link");
    }
}
