using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.UnitTests.Application.Cartoes;
using Bank.SharedKernel;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cobrancas;

/// <summary>Emissão, visibilidade, lista e cancelamento (specs/014-cartao-credito-cobrancas, US2).</summary>
public sealed class CobrancasTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private EmitirCobranca Emitir() => new(_banco, _banco, _banco.Bandeiras, _banco.InformacoesEstorno(), _banco, _banco, _banco, _banco.Calendario, _banco.Relogio, _banco.MetricasCobrancas, new LoggerCapturado<EmitirCobranca>());

    private CancelarCobranca Cancelar() => new(_banco, _banco, _banco.Bandeiras, _banco, _banco.InformacoesEstorno(), _banco, _banco.Calendario, _banco.Relogio, _banco.MetricasCobrancas, new LoggerCapturado<CancelarCobranca>());

    [Fact]
    public async Task Emitir_GravaNaCarteiraDoLojista()
    {
        var pj = _banco.CriarPj();

        var resultado = await Emitir().ExecutarAsync(new EmitirCobrancaComando(pj.Id, 10m, " Café "), Ct);

        var cobranca = Assert.Single(_banco.Cobrancas);
        Assert.Equal((pj.Carteira.Id, 10m, "Café"), (cobranca.CarteiraDestinoId, cobranca.Valor, cobranca.Descricao));
        Assert.Equal(cobranca.Id, resultado.Valor.Dados.CobrancaId);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.emitidas");
    }

    /// <summary>Código curto (specs/015-frontend-cartao-credito, research R1).</summary>
    [Fact]
    public async Task Emitir_CodigoRepetido_SorteiaOutro()
    {
        var pj = _banco.CriarPj();
        for (var i = 0; i < EmitirCobranca.MaximoTentativas - 1; i++)
        {
            _banco.Confirmacoes.Enqueue(ResultadoGravacao.CodigoDeCobrancaDuplicado);
        }

        var resultado = await Emitir().ExecutarAsync(new EmitirCobrancaComando(pj.Id, 10m, "Café"), Ct);

        var cobranca = Assert.Single(_banco.Cobrancas);
        Assert.Equal(cobranca.Codigo, resultado.Valor.Dados.Codigo);
        Assert.Single(_banco.Medicoes, m => m.Nome == "bank.cobrancas.emitidas");
    }

    [Fact]
    public async Task Emitir_CincoCodigosRepetidos_FalhaSemGravarNemMedir()
    {
        var pj = _banco.CriarPj();
        for (var i = 0; i < 5; i++)
        {
            _banco.Confirmacoes.Enqueue(ResultadoGravacao.CodigoDeCobrancaDuplicado);
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => Emitir().ExecutarAsync(new EmitirCobrancaComando(pj.Id, 10m, "Café"), Ct));

        Assert.Empty(_banco.Confirmacoes);
        Assert.Empty(_banco.Cobrancas);
        Assert.DoesNotContain(_banco.Medicoes, m => m.Nome == "bank.cobrancas.emitidas");
    }

    [Fact]
    public async Task ConsultarPorCodigo_MesmaVisibilidade_EMalformadoOuInexistente()
    {
        var pj = _banco.CriarPj();
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        var outraPj = _banco.CriarPj();
        var paga = _banco.Comprar(cartao, pj, 10m);
        var codigo = _banco.Cobrancas.Single(c => c.Id.Valor == paga.Compra.CobrancaId.Valor).Codigo;
        var casoDeUso = new ConsultarCobrancaPorCodigo(_banco, _banco.Bandeiras, _banco.InformacoesEstorno());

        foreach (var forma in new[] { codigo.ToString(), codigo.Valor, codigo.Valor.ToLowerInvariant() })
        {
            Assert.NotNull((await casoDeUso.ExecutarAsync(new ConsultarCobrancaPorCodigoConsulta(pj.Id, forma), Ct)).Valor.Pagamento);
        }

        Assert.NotNull((await casoDeUso.ExecutarAsync(new ConsultarCobrancaPorCodigoConsulta(pf.Id, codigo.Valor), Ct)).Valor.Pagamento);
        Assert.Null((await casoDeUso.ExecutarAsync(new ConsultarCobrancaPorCodigoConsulta(outraPj.Id, codigo.Valor), Ct)).Valor.Pagamento);
        foreach (var invalido in new[] { null, "", "abc", "22222222" })
        {
            Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await casoDeUso.ExecutarAsync(new ConsultarCobrancaPorCodigoConsulta(pf.Id, invalido), Ct)).Erros));
        }
    }

    [Fact]
    public async Task Emitir_Invalida_TodosOsErros_EUsuarioInexistente()
    {
        Assert.Equal(["valor", "descricao"], (await Emitir().ExecutarAsync(new EmitirCobrancaComando(_banco.CriarPj().Id, 0m, ""), Ct)).Erros.Select(e => e.Campo));
        Assert.Equal(ErrosUsuario.NaoEncontrado, Assert.Single((await Emitir().ExecutarAsync(new EmitirCobrancaComando(UsuarioId.Novo(CartoesDeTeste.Agora), 1m, "x"), Ct)).Erros));
        Assert.Empty(_banco.Cobrancas);
    }

    [Fact]
    public async Task Consultar_PagamentoERecusaConformeQuemVe()
    {
        var pj = _banco.CriarPj();
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        var terceiro = _banco.CriarPf();
        var pagamento = _banco.Comprar(cartao, pj, 10m);
        var recusada = _banco.CriarCobranca(pj);
        recusada.RegistrarRecusa(MotivoRecusa.LimiteInsuficiente, CartoesDeTeste.Agora);

        Assert.NotNull((await ConsultarAsync(pj.Id, CobrancaId.De(pagamento.Compra.CobrancaId.Valor))).Pagamento);
        Assert.NotNull((await ConsultarAsync(pf.Id, CobrancaId.De(pagamento.Compra.CobrancaId.Valor))).Pagamento);
        Assert.Null((await ConsultarAsync(terceiro.Id, CobrancaId.De(pagamento.Compra.CobrancaId.Valor))).Pagamento);
        Assert.Equal(MotivoRecusa.LimiteInsuficiente, (await ConsultarAsync(pj.Id, recusada.Id)).UltimaRecusa!.Motivo);
        Assert.Null((await ConsultarAsync(pf.Id, recusada.Id)).UltimaRecusa);
        Assert.Null((await ConsultarAsync(pj.Id, recusada.Id)).Pagamento);

        async Task<DetalheCobranca> ConsultarAsync(UsuarioId quem, CobrancaId id) =>
            (await new ConsultarCobranca(_banco, _banco.Bandeiras, _banco.InformacoesEstorno()).ExecutarAsync(new ConsultarCobrancaConsulta(quem, id.ToString()), Ct)).Valor;
    }

    [Fact]
    public async Task Consultar_InvalidaOuInexistente()
    {
        var casoDeUso = new ConsultarCobranca(_banco, _banco.Bandeiras, _banco.InformacoesEstorno());
        var quem = _banco.CriarPf().Id;

        Assert.Equal(ConsultarCobranca.CampoIdentificador, Assert.Single((await casoDeUso.ExecutarAsync(new ConsultarCobrancaConsulta(quem, "x"), Ct)).Erros).Campo);
        Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await casoDeUso.ExecutarAsync(new ConsultarCobrancaConsulta(quem, Guid.NewGuid().ToString()), Ct)).Erros));
    }

    [Fact]
    public async Task Listar_FiltroEPagina()
    {
        var pj = _banco.CriarPj();
        _banco.CriarCobranca(pj);
        _banco.CriarCobranca(pj).Cancelar(CartoesDeTeste.Agora, CartoesDeTeste.Hoje, "Cafeteria Ltda");
        _banco.CriarCobranca(_banco.CriarPj());
        var casoDeUso = new ListarMinhasCobrancas(_banco, _banco.Bandeiras, _banco.InformacoesEstorno());

        var todas = (await casoDeUso.ExecutarAsync(new ListarMinhasCobrancasConsulta(pj.Id, null, null, null), Ct)).Valor;
        Assert.Equal((2, 1, 20), (todas.TotalItens, todas.PaginaAtual, todas.TamanhoPagina));
        Assert.Single((await casoDeUso.ExecutarAsync(new ListarMinhasCobrancasConsulta(pj.Id, "Cancelada", "1", "5"), Ct)).Valor.Itens);
        Assert.Equal(["status", "pagina"], (await casoDeUso.ExecutarAsync(new ListarMinhasCobrancasConsulta(pj.Id, "x", "0", null), Ct)).Erros.Select(e => e.Campo));
    }

    [Fact]
    public async Task Cancelar_SoAPropriaPendente()
    {
        var (pj, outra) = (_banco.CriarPj(), _banco.CriarPj());
        var cobranca = _banco.CriarCobranca(pj);

        Assert.Equal("cobrancaId", Assert.Single((await Cancelar().ExecutarAsync(new CancelarCobrancaComando(pj.Id, "x"), Ct)).Erros).Campo);
        Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await Cancelar().ExecutarAsync(new CancelarCobrancaComando(outra.Id, cobranca.Id.ToString()), Ct)).Erros));
        Assert.Equal(StatusCobranca.Pendente, cobranca.Status);

        Assert.Equal(StatusCobranca.Cancelada, (await Cancelar().ExecutarAsync(new CancelarCobrancaComando(pj.Id, cobranca.Id.ToString()), Ct)).Valor.Dados.Status);
        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single((await Cancelar().ExecutarAsync(new CancelarCobrancaComando(pj.Id, cobranca.Id.ToString()), Ct)).Erros));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.canceladas");
    }

    [Fact]
    public async Task Cancelar_PublicaOEncerramento_ComALojaEADestinataria()
    {
        var pj = _banco.CriarPj();
        var pf = _banco.CriarPf();
        var direcionada = _banco.CriarCobranca(pj, 250m, pf.Id);
        var porLink = _banco.CriarCobranca(pj);

        await Cancelar().ExecutarAsync(new CancelarCobrancaComando(pj.Id, direcionada.Id.ToString()), Ct);
        await Cancelar().ExecutarAsync(new CancelarCobrancaComando(pj.Id, porLink.Id.ToString()), Ct);
        await Cancelar().ExecutarAsync(new CancelarCobrancaComando(pj.Id, porLink.Id.ToString()), Ct);

        Assert.Equal(
            [(direcionada.Id, pj.NomeCompleto, (UsuarioId?)pf.Id), (porLink.Id, pj.NomeCompleto, null)],
            _banco.Encerramentos.Cast<CobrancaCancelada>().Select(e => (e.CobrancaId, e.LojistaNome, e.DestinatarioUsuarioId)));
    }

    [Fact]
    public async Task Falha_DesfazATransacao()
    {
        var cobranca = _banco.CriarCobranca(_banco.CriarPj());
        _banco.FalharAoBloquear = cobranca.Id.Valor;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Cancelar().ExecutarAsync(new CancelarCobrancaComando(cobranca.LojistaUsuarioId, cobranca.Id.ToString()), Ct));

        Assert.Equal(1, _banco.Desfeitas);
    }

    // Cobrança direcionada (specs/028-notificacoes-clientes, US5; FR-025 a FR-030; R5, R6, R8; T048).

    private const string CpfDestinataria = "39053344705";

    private Task<Resultado<DetalheCobranca>> EmitirParaAsync(UsuarioComCarteira lojista, string? documento, decimal? valor = 250m, string? descricao = "Pedido 1234") =>
        Emitir().ExecutarAsync(new EmitirCobrancaComando(lojista.Id, valor, descricao, documento), Ct);

    [Fact]
    public async Task Emitir_ParaPfComCartaoAtivo_Direcionada_ComEventoDeEmissao()
    {
        var pj = _banco.CriarPj();
        var (pf, _, _) = _banco.CriarPfComCartao(documento: CpfDestinataria);

        var resultado = await EmitirParaAsync(pj, "390.533.447-05");

        var cobranca = Assert.Single(_banco.Cobrancas);
        Assert.Equal(pf.Id, cobranca.DestinatarioUsuarioId);
        var destinatario = resultado.Valor.Dados.Destinatario!;
        Assert.Equal((pf.Id, pf.NomeCompleto), (destinatario.UsuarioId, destinatario.Nome));
        Assert.DoesNotContain(CpfDestinataria, destinatario.DocumentoMascarado, StringComparison.Ordinal);
        var emissao = Assert.Single(_banco.Emissoes);
        Assert.Equal((cobranca.Id, (UsuarioId?)pf.Id, pj.NomeCompleto, 250m), (emissao.CobrancaId, emissao.DestinatarioUsuarioId, emissao.LojistaNome, emissao.Valor));
    }

    [Fact]
    public async Task Emitir_SemDestinatario_PorLink_ComEventoSemDestinatario()
    {
        var pj = _banco.CriarPj();

        var resultado = await EmitirParaAsync(pj, null);

        Assert.Null(resultado.Valor.Dados.DestinatarioUsuarioId);
        Assert.Null(Assert.Single(_banco.Emissoes).DestinatarioUsuarioId);
    }

    [Theory]
    [InlineData("123", null)] // mensagem de NormalizarDocumento
    [InlineData("11144477735", "Nenhum cliente encontrado com este CPF.")]
    [InlineData("12ABC34501DE35", "A cobrança direcionada só pode ser emitida para pessoa física.")]
    [InlineData("52998224725", "Este cliente não tem cartão de crédito ativo.")]
    public async Task Emitir_DestinatarioInvalido_ErroNoCampo_SemGravar(string documento, string? mensagem)
    {
        var pj = _banco.CriarPj();
        _banco.CriarPf(); // 529.982.247-25, sem cartão

        var resultado = await EmitirParaAsync(pj, documento);

        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(EmitirCobranca.CampoDestinatario, erro.Campo);
        if (mensagem is not null)
        {
            Assert.Equal(mensagem, erro.Mensagem);
        }

        Assert.Empty(_banco.Cobrancas);
        Assert.Empty(_banco.Emissoes);
    }

    [Fact]
    public async Task Emitir_PfComCartaoPendente_SemCartaoAtivo()
    {
        var pj = _banco.CriarPj();
        _banco.CriarPfComCartao(ativo: false, documento: CpfDestinataria);

        Assert.Equal("Este cliente não tem cartão de crédito ativo.", Assert.Single((await EmitirParaAsync(pj, CpfDestinataria)).Erros).Mensagem);
    }

    [Fact]
    public async Task Emitir_ErrosDoDestinatario_SomadosAosOutros()
    {
        var pj = _banco.CriarPj();

        var resultado = await EmitirParaAsync(pj, "11144477735", valor: null, descricao: " ");

        Assert.Equal(3, resultado.Erros.Count);
        Assert.Contains(resultado.Erros, e => e.Campo == EmitirCobranca.CampoDestinatario);
        Assert.Empty(_banco.Cobrancas);
    }

    // Prazo da direcionada (specs/030-cobrancas-recebidas, FR-001, FR-002, FR-006; R10; T004).

    [Theory]
    [InlineData(null, 7)]
    [InlineData(1, 1)]
    [InlineData(30, 30)]
    public async Task Emitir_Direcionada_PrazoInformadoOuSete(int? prazo, int dias)
    {
        _banco.CriarPfComCartao(documento: CpfDestinataria);

        var resultado = await Emitir().ExecutarAsync(new EmitirCobrancaComando(_banco.CriarPj().Id, 250m, "Pedido", CpfDestinataria, prazo), Ct);

        Assert.Equal(CartoesDeTeste.Hoje.AddDays(dias), resultado.Valor.Dados.ValidaAte);
        Assert.Equal(CartoesDeTeste.Hoje.AddDays(dias), Assert.Single(_banco.Cobrancas).ValidaAte);
    }

    [Fact]
    public async Task Emitir_PrazoForaDoIntervalo_SomadoAosOutrosErros()
    {
        var pj = _banco.CriarPj();
        _banco.CriarPfComCartao(documento: CpfDestinataria);

        var resultado = await Emitir().ExecutarAsync(new EmitirCobrancaComando(pj.Id, 0m, "", "11144477735", 31), Ct);
        var soOPrazo = await Emitir().ExecutarAsync(new EmitirCobrancaComando(pj.Id, 10m, "x", CpfDestinataria, 0), Ct);

        Assert.Equal(["valor", "descricao", "destinatarioDocumento", "prazoDias"], resultado.Erros.Select(e => e.Campo));
        Assert.Equal("Informe um prazo de 1 a 30 dias.", resultado.Erros[^1].Mensagem);
        Assert.Equal("prazoDias", Assert.Single(soOPrazo.Erros).Campo);
        Assert.Empty(_banco.Cobrancas);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task Emitir_PorLinkComPrazo_ErroNoCampo(string? documento)
    {
        var erro = Assert.Single((await Emitir().ExecutarAsync(new EmitirCobrancaComando(_banco.CriarPj().Id, 10m, "x", documento, 7), Ct)).Erros);

        Assert.Equal(("prazoDias", "O prazo só vale para cobrança enviada a uma pessoa."), (erro.Campo, erro.Mensagem));
        Assert.Empty(_banco.Cobrancas);
    }

    /// <summary>22h de Brasília já é o dia seguinte em UTC: o prazo conta do dia de Brasília.</summary>
    [Fact]
    public async Task Emitir_ANoite_ContaDoDiaDeBrasilia()
    {
        _banco.CriarPfComCartao(documento: CpfDestinataria);
        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 11, 1, 0, 0, TimeSpan.Zero); // 10/12, 22h em Brasília

        var resultado = await EmitirParaAsync(_banco.CriarPj(), CpfDestinataria);

        Assert.Equal(new DateOnly(2026, 12, 17), resultado.Valor.Dados.ValidaAte);
    }

    [Fact]
    public async Task Cancelar_Vencida_NaoPendente()
    {
        var pj = _banco.CriarPj();
        var cobranca = _banco.CriarCobranca(pj, destinatario: _banco.CriarPf().Id);
        _banco.Relogio.Agora = CartoesDeTeste.Agora.AddDays(Cobranca.PrazoPadraoDias + 1);

        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single((await Cancelar().ExecutarAsync(new CancelarCobrancaComando(pj.Id, cobranca.Id.ToString()), Ct)).Erros));
        Assert.Null(cobranca.CanceladaEm);
    }

    [Fact]
    public async Task Direcionada_TerceiroNaoVe_LojistaEDestinatariaVeem()
    {
        var pj = _banco.CriarPj();
        var (pf, _, _) = _banco.CriarPfComCartao(documento: CpfDestinataria);
        var terceiro = _banco.CriarPf();
        var emitida = (await EmitirParaAsync(pj, CpfDestinataria)).Valor.Dados;
        var porId = new ConsultarCobranca(_banco, _banco.Bandeiras, _banco.InformacoesEstorno());
        var porCodigo = new ConsultarCobrancaPorCodigo(_banco, _banco.Bandeiras, _banco.InformacoesEstorno());

        foreach (var quem in new[] { pj.Id, pf.Id })
        {
            Assert.True((await porId.ExecutarAsync(new ConsultarCobrancaConsulta(quem, emitida.CobrancaId.ToString()), Ct)).Sucesso);
            Assert.True((await porCodigo.ExecutarAsync(new ConsultarCobrancaPorCodigoConsulta(quem, emitida.Codigo.ToString()), Ct)).Sucesso);
        }

        Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await porId.ExecutarAsync(new ConsultarCobrancaConsulta(terceiro.Id, emitida.CobrancaId.ToString()), Ct)).Erros));
        Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await porCodigo.ExecutarAsync(new ConsultarCobrancaPorCodigoConsulta(terceiro.Id, emitida.Codigo.ToString()), Ct)).Erros));
    }

    [Fact]
    public async Task Direcionada_PagamentoPorLink_TerceiroNaoEncontrada_DestinatariaDirecionada()
    {
        var pj = _banco.CriarPj();
        var (pf, _, _) = _banco.CriarPfComCartao(documento: CpfDestinataria);
        var terceiro = _banco.CriarPf();
        var emitida = (await EmitirParaAsync(pj, CpfDestinataria)).Valor.Dados;
        var pagar = new PagarCobranca(_banco, _banco, new PagamentosCartoesFalsos(), _banco, _banco, _banco.Calendario, _banco.Relogio, new LoggerCapturado<PagarCobranca>());

        Task<Resultado<CobrancaPagaComCartao>> PagarAsync(UsuarioId quem) => pagar.ExecutarAsync(
            new PagarCobrancaComando(quem, emitida.CobrancaId.ToString(), Guid.NewGuid().ToString(), "LUCAS", "4000001234567899", "11/31", "123"), Ct);

        Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await PagarAsync(terceiro.Id)).Erros));
        Assert.Equal(ErrosCobranca.Direcionada, Assert.Single((await PagarAsync(pf.Id)).Erros));
        Assert.Equal(StatusCobranca.Pendente, Assert.Single(_banco.Cobrancas).Status);
    }
}
