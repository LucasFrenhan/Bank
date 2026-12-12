using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Cobrancas.Application.Recebiveis;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Application.Cobrancas;

/// <summary>
/// Efeito do estorno no cobrador (specs/027-pagamento-parcial-estorno, FR-010, FR-010a, FR-020; research R8, R9; T059):
/// recebível pendente é suspenso sem débito; já pago, debita o que o cobrador recebeu; a decisão cancela, retoma, devolve
/// ou debita de novo (tardia, com dívida), cada movimento com o próprio id de origem.
/// </summary>
public sealed class EstornoCobrancaTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    /// <summary>Cobrança de 200 paga com cartão; prazo de estorno largo para os casos em que o recebível já foi liquidado.</summary>
    private async Task<(UsuarioComCarteira Pj, Cobranca Cobranca, Recebivel Recebivel)> PagaAsync(decimal valor = 200m)
    {
        _banco.Opcoes.PrazoEstornoDias = 90;
        var pj = _banco.CriarPj();
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var cobranca = _banco.CriarCobranca(pj, valor);
        await _banco.PagarComCartaoAsync(pf, cartao, dados, cobranca);
        _banco.Saida.Eventos.Clear();
        return (pj, cobranca, _banco.Recebiveis.Single(r => r.CobrancaId == cobranca.Id));
    }

    private async Task LiquidarAsync()
    {
        _banco.Relogio.Agora = new DateTimeOffset(2027, 1, 7, 3, 0, 0, TimeSpan.Zero);
        await _banco.ProcessarRecebiveisDoDia().ExecutarAsync(Ct);
        _banco.Relogio.Agora = new DateTimeOffset(2027, 1, 7, 15, 0, 0, TimeSpan.Zero);
    }

    /// <summary>Gasta parte do saldo do lojista, numa transação própria.</summary>
    private async Task GastarAsync(UsuarioComCarteira pj, decimal valor)
    {
        await _banco.IniciarAsync(Ct);
        Assert.True((await _banco.Movimentacao.DebitarAsync(
            new Movimentacao(pj.Carteira.Id, valor, TipoLancamento.PagamentoFatura, OrigemId.De(Guid.NewGuid()), "gasto", _banco.Relogio.Agora), Ct)).Sucesso);
        await _banco.ConfirmarAsync(Ct);
    }

    private Task<Resultado<DetalheCobranca>> SolicitarAsync(UsuarioComCarteira pj, Cobranca cobranca, Guid? chave = null) =>
        _banco.SolicitarEstorno().ExecutarAsync(new SolicitarEstornoComando(pj.Id, cobranca.Id.ToString(), (chave ?? Guid.NewGuid()).ToString()), Ct);

    private async Task<DetalheCobranca> ConsultarAsync(UsuarioId quem, Cobranca cobranca) =>
        (await new ConsultarCobranca(_banco, _banco.Bandeiras, _banco.InformacoesEstorno()).ExecutarAsync(new ConsultarCobrancaConsulta(quem, cobranca.Id.ToString()), Ct)).Valor;

    /// <summary>Decide o estorno da cobrança como o Worker: Preparar e Concluir numa transação.</summary>
    private async Task DecidirAsync(Cobranca cobranca, EstadoEstorno estado, bool tardia = false, Estorno? estorno = null)
    {
        estorno ??= _banco.Estornos.Single(e => e.CobrancaId.Valor == cobranca.Id.Valor);
        var referencia = ReferenciaCobranca.De(cobranca.Id.Valor);
        var reacao = _banco.ReacaoEstorno();
        await _banco.IniciarAsync(Ct);
        await reacao.PrepararAsync(referencia, Ct);
        await reacao.ConcluirAsync(
            new DecisaoEstorno(EstornoRef.De(estorno.Id.Valor), referencia, OrigemEstorno.Cobrador, estado, tardia, _banco.Relogio.Agora), Ct);
        await _banco.ConfirmarAsync(Ct);
    }

    [Fact]
    public async Task Pendente_SuspendeSemDebitoNemSaldo()
    {
        var (pj, cobranca, recebivel) = await PagaAsync();
        Assert.Equal(0m, pj.Carteira.Saldo);

        var detalhe = (await SolicitarAsync(pj, cobranca)).Valor;

        Assert.True(recebivel.Suspenso);
        var efeito = Assert.Single(_banco.EstornosCobranca);
        Assert.Equal((FormaEstornoCobranca.RecebivelSuspenso, 0m, (Guid?)null), (efeito.Forma, efeito.Valor, efeito.OrigemDebito));
        Assert.Empty(_banco.Lancamentos);
        Assert.Equal(EstadoEstorno.AguardandoBandeira, detalhe.Estorno!.Estado);
        Assert.Null(detalhe.Estorno.ValorDebitado);
        Assert.Equal(new DisponibilidadeEstorno(false, ErrosCartoes.EstornoJaExistente.Codigo, null), detalhe.EstornoDisponivel);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.estornos_solicitados" && m.Tags["efeito"] == "suspensao");
        Assert.Equal("cartoes.estorno-solicitado", Assert.Single(_banco.Saida.Eventos).Tipo);
    }

    [Fact]
    public async Task Liquidado_DebitaOValorDaCobranca()
    {
        var (pj, cobranca, _) = await PagaAsync();
        await LiquidarAsync();
        Assert.Equal(200m, pj.Carteira.Saldo);

        var detalhe = (await SolicitarAsync(pj, cobranca)).Valor;

        Assert.Equal(0m, pj.Carteira.Saldo);
        var debito = Assert.Single(_banco.Lancamentos, l => l.Tipo == TipoLancamento.EstornoCompra);
        var efeito = Assert.Single(_banco.EstornosCobranca);
        Assert.Equal((200m, FormaEstornoCobranca.DebitoCarteira, efeito.OrigemDebito!.Value), (debito.Valor, efeito.Forma, debito.OrigemId!.Value.Valor));
        Assert.Equal(200m, detalhe.Estorno!.ValorDebitado);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.estornos_solicitados" && m.Tags["efeito"] == "debito");
    }

    [Fact]
    public async Task Antecipado_DebitaOLiquido()
    {
        var (pj, cobranca, recebivel) = await PagaAsync();
        Assert.True((await _banco.AnteciparRecebivel().ExecutarAsync(new AnteciparRecebivelComando(pj.Id, recebivel.Id.ToString(), Guid.NewGuid().ToString()), Ct)).Sucesso);
        Assert.Equal(196m, pj.Carteira.Saldo);

        Assert.True((await SolicitarAsync(pj, cobranca)).Sucesso);

        Assert.Equal((0m, 196m), (pj.Carteira.Saldo, Assert.Single(_banco.EstornosCobranca).Valor));
    }

    [Fact]
    public async Task SemSaldo_SaldoInsuficiente_NadaGravado()
    {
        var (pj, cobranca, recebivel) = await PagaAsync();
        Assert.True(recebivel.Liquidar(new DateOnly(2027, 1, 7), _banco.Relogio.Agora)); // liquidado, mas o saldo já foi gasto

        var resultado = await SolicitarAsync(pj, cobranca);

        Assert.Equal(SolicitarEstorno.SaldoInsuficiente, Assert.Single(resultado.Erros));
        Assert.Equal("saldo-insuficiente", resultado.Erros[0].Codigo);
        Assert.Empty(_banco.Estornos);
        Assert.Empty(_banco.EstornosCobranca);
        Assert.Empty(_banco.Lancamentos);
        Assert.Equal(1, _banco.Desfeitas); // o evento do outbox some com a transação desfeita (a saída falsa não desfaz)
    }

    [Fact]
    public async Task MesmaChave_DevolveOMesmo_SemNovoEfeito()
    {
        var (pj, cobranca, _) = await PagaAsync();
        var chave = Guid.NewGuid();
        await SolicitarAsync(pj, cobranca, chave);

        var repetido = await SolicitarAsync(pj, cobranca, chave);

        Assert.True(repetido.Sucesso);
        Assert.Single(_banco.EstornosCobranca);
        Assert.Single(_banco.Estornos);
    }

    [Fact]
    public async Task DeOutroLojista_NaoEncontrada()
    {
        var (_, cobranca, _) = await PagaAsync();

        Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await SolicitarAsync(_banco.CriarPj(), cobranca)).Erros));
        Assert.Empty(_banco.Estornos);
    }

    [Fact]
    public async Task Aprovado_CancelaOPendente()
    {
        var (pj, cobranca, recebivel) = await PagaAsync();
        await SolicitarAsync(pj, cobranca);

        await DecidirAsync(cobranca, EstadoEstorno.Aprovado);

        Assert.Equal((SituacaoRecebivel.Cancelado, false), (recebivel.Situacao, recebivel.Suspenso));
        Assert.True(Assert.Single(_banco.EstornosCobranca).Concluido);
        Assert.Empty(_banco.Lancamentos);
    }

    [Theory]
    [InlineData(EstadoEstorno.Recusado)]
    [InlineData(EstadoEstorno.Expirado)]
    public async Task RecusadoOuExpirado_RetomaOPendente(EstadoEstorno estado)
    {
        var (pj, cobranca, recebivel) = await PagaAsync();
        await SolicitarAsync(pj, cobranca);

        await DecidirAsync(cobranca, estado);

        Assert.Equal((SituacaoRecebivel.Pendente, false), (recebivel.Situacao, recebivel.Suspenso));
        Assert.True(Assert.Single(_banco.EstornosCobranca).Concluido);
    }

    [Fact]
    public async Task Recusado_DevolveODebito_UmaVez()
    {
        var (pj, cobranca, _) = await PagaAsync();
        await LiquidarAsync();
        await SolicitarAsync(pj, cobranca);

        await DecidirAsync(cobranca, EstadoEstorno.Recusado);
        await DecidirAsync(cobranca, EstadoEstorno.Recusado);

        Assert.Equal(200m, pj.Carteira.Saldo);
        var devolucao = Assert.Single(_banco.Lancamentos, l => l.Tipo == TipoLancamento.DevolucaoEstorno);
        var efeito = Assert.Single(_banco.EstornosCobranca);
        Assert.Equal((200m, efeito.OrigemDevolucao!.Value), (devolucao.Valor, devolucao.OrigemId!.Value.Valor));
    }

    [Fact]
    public async Task AprovacaoTardia_DepoisDaDevolucao_DebitaDeNovoComDivida_IdsDistintos()
    {
        var (pj, cobranca, _) = await PagaAsync();
        await LiquidarAsync();
        await SolicitarAsync(pj, cobranca);
        await DecidirAsync(cobranca, EstadoEstorno.Expirado);
        Assert.Equal(200m, pj.Carteira.Saldo);
        await GastarAsync(pj, 150m);

        await DecidirAsync(cobranca, EstadoEstorno.Aprovado, tardia: true);

        var efeito = Assert.Single(_banco.EstornosCobranca);
        Assert.NotNull(efeito.OrigemDebitoTardio);
        Assert.Equal(3, new[] { efeito.OrigemDebito, efeito.OrigemDevolucao, efeito.OrigemDebitoTardio }.Distinct().Count());
        Assert.Equal(0m, pj.Carteira.Saldo);
        var divida = Assert.Single(_banco.Dividas);
        Assert.Equal((150m, efeito.OrigemDebitoTardio!.Value), (divida.ValorRestante, divida.OrigemId.Valor));
    }

    [Fact]
    public async Task AprovacaoTardia_DoPendenteRetomado_Cancela()
    {
        var (pj, cobranca, recebivel) = await PagaAsync();
        await SolicitarAsync(pj, cobranca);
        await DecidirAsync(cobranca, EstadoEstorno.Expirado);

        await DecidirAsync(cobranca, EstadoEstorno.Aprovado, tardia: true);

        Assert.Equal(SituacaoRecebivel.Cancelado, recebivel.Situacao);
        Assert.Empty(_banco.Lancamentos);
    }

    [Fact]
    public async Task IniciadoPelaBandeira_SemPedido_LiquidadoDebitaComDivida()
    {
        var (pj, cobranca, _) = await PagaAsync();
        await LiquidarAsync();
        var compra = _banco.Compras.Single(c => c.CobrancaId.Valor == cobranca.Id.Valor);
        var estorno = Estorno.PelaBandeira(compra, EstornoBandeiraId.De(Guid.NewGuid()), _banco.Relogio.Agora, _banco.Relogio.Agora);
        await GastarAsync(pj, 120m);

        await DecidirAsync(cobranca, EstadoEstorno.Aprovado, estorno: estorno);

        var efeito = Assert.Single(_banco.EstornosCobranca);
        Assert.Equal((FormaEstornoCobranca.DebitoCarteira, 200m, true), (efeito.Forma, efeito.Valor, efeito.Concluido));
        Assert.Equal((0m, 120m), (pj.Carteira.Saldo, Assert.Single(_banco.Dividas).ValorRestante));
        var debitado = _banco.Lancamentos.Where(l => l.Tipo == TipoLancamento.EstornoCompra).Sum(l => l.Valor);
        Assert.Equal(200m, debitado + _banco.Dividas.Sum(d => d.ValorOriginal)); // SC-007: débito + dívida = valor recebido
    }

    [Fact]
    public async Task IniciadoPelaBandeira_SemPedido_PendenteCancelado()
    {
        var (_, cobranca, recebivel) = await PagaAsync();
        var compra = _banco.Compras.Single(c => c.CobrancaId.Valor == cobranca.Id.Valor);
        var estorno = Estorno.PelaBandeira(compra, EstornoBandeiraId.De(Guid.NewGuid()), _banco.Relogio.Agora, _banco.Relogio.Agora);

        await DecidirAsync(cobranca, EstadoEstorno.Aprovado, estorno: estorno);

        Assert.Equal(SituacaoRecebivel.Cancelado, recebivel.Situacao);
        Assert.Equal(FormaEstornoCobranca.RecebivelSuspenso, Assert.Single(_banco.EstornosCobranca).Forma);
    }

    [Fact]
    public async Task Disponibilidade_ValorADebitar_PeloRecebivel_SoParaOEmissor()
    {
        var (pj, cobranca, recebivel) = await PagaAsync();
        var pagador = _banco.Cobrancas.Single(c => c.Id == cobranca.Id).PagadorUsuarioId!.Value;

        Assert.Equal(new DisponibilidadeEstorno(true, null, 0m), (await ConsultarAsync(pj.Id, cobranca)).EstornoDisponivel);
        Assert.Null((await ConsultarAsync(pagador, cobranca)).EstornoDisponivel);

        Assert.True((await _banco.AnteciparRecebivel().ExecutarAsync(new AnteciparRecebivelComando(pj.Id, recebivel.Id.ToString(), Guid.NewGuid().ToString()), Ct)).Sucesso);
        Assert.Equal(196m, (await ConsultarAsync(pj.Id, cobranca)).EstornoDisponivel!.ValorADebitar);

        var (pj2, cobranca2, _) = await PagaAsync(80m);
        await LiquidarAsync();
        Assert.Equal(80m, (await ConsultarAsync(pj2.Id, cobranca2)).EstornoDisponivel!.ValorADebitar);
    }

    [Fact]
    public async Task Pagador_VeOEstornoSemOValorDebitado()
    {
        var (pj, cobranca, _) = await PagaAsync();
        await LiquidarAsync();
        await SolicitarAsync(pj, cobranca);
        var pagador = _banco.Cobrancas.Single(c => c.Id == cobranca.Id).PagadorUsuarioId!.Value;

        var detalhe = await ConsultarAsync(pagador, cobranca);

        Assert.Equal((EstadoEstorno.AguardandoBandeira, (decimal?)null), (detalhe.Estorno!.Estado, detalhe.Estorno.ValorDebitado));
    }
}
