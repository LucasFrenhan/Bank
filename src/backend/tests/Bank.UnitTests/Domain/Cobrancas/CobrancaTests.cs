using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Domain.Cobrancas;

/// <summary>Cobrança e efeitos do pagamento (specs/014-cartao-credito-cobrancas, FR-009, FR-010, FR-013, FR-018).</summary>
public class CobrancaTests
{
    private static readonly DateTimeOffset Agora = CartoesDeTeste.Agora;
    private static readonly DateOnly Hoje = CartoesDeTeste.Hoje;

    [Fact]
    public void Emitir_NascePendente()
    {
        var cobranca = CartoesDeTeste.Cobranca();

        Assert.Equal(StatusCobranca.Pendente, cobranca.Status);
        Assert.Equal((299.90m, "Café Especial", Agora), (cobranca.Valor, cobranca.Descricao, cobranca.CriadoEm));
        Assert.Null(cobranca.PagaEm);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Descricao_Obrigatoria(string? texto) =>
        Assert.Equal(Cobranca.CampoDescricao, Assert.Single(Cobranca.ValidarDescricao(texto).Erros).Campo);

    [Fact]
    public void Descricao_Ate200_SemEspacosNasPontas()
    {
        Assert.Equal("Café", Cobranca.ValidarDescricao("  Café ").Valor);
        Assert.True(Cobranca.ValidarDescricao(new string('a', 200)).Sucesso);
        Assert.False(Cobranca.ValidarDescricao(new string('a', 201)).Sucesso);
    }

    [Fact]
    public void Cancelar_SoPendente()
    {
        var cobranca = CartoesDeTeste.Cobranca();

        Assert.True(cobranca.Cancelar(Agora.AddMinutes(1), Hoje, "Cafeteria Ltda").Sucesso);
        Assert.Equal((StatusCobranca.Cancelada, Agora.AddMinutes(1)), (cobranca.Status, cobranca.CanceladaEm));
        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single(cobranca.Cancelar(Agora, Hoje, "Cafeteria Ltda").Erros));
    }

    [Fact]
    public void Cancelar_Paga_Recusa()
    {
        var cartao = CartoesDeTeste.Cartao();
        var cobranca = CartoesDeTeste.Cobranca();
        CartoesDeTeste.Pagar(cobranca, cartao, CartoesDeTeste.Fatura(cartao));

        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single(cobranca.Cancelar(Agora, Hoje, "Cafeteria Ltda").Erros));
        Assert.Equal(StatusCobranca.Paga, cobranca.Status);
    }

    [Fact]
    public void Recusa_MantemPendenteComMotivoEInstante()
    {
        var cobranca = CartoesDeTeste.Cobranca();
        var recusa = AutorizacaoCartao.Recusar(ReferenciaCobranca.De(cobranca.Id.Valor), PlanoParcelamento.AVista(cobranca.Valor), UsuarioId.Novo(Agora), null, CartoesDeTeste.Numero, MotivoRecusa.CartaoNaoAutorizado, Guid.NewGuid(), Agora);

        cobranca.RegistrarRecusa(recusa.Motivo!.Value, recusa.CriadoEm);

        Assert.Equal(StatusCobranca.Pendente, cobranca.Status);
        Assert.Equal((MotivoRecusa.CartaoNaoAutorizado, Agora), (cobranca.UltimaRecusaMotivo, cobranca.UltimaRecusaEm));
        Assert.Equal((ResultadoAutorizacao.Recusada, "7899", "001"), (recusa.Resultado, recusa.UltimosDigitos, recusa.CodigoBandeira));
        Assert.Null(recusa.CodigoAutorizacao);
        Assert.Null(recusa.CartaoId);
    }

    [Fact]
    public void Pagar_ProduzTodosOsEfeitos()
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = CartoesDeTeste.Fatura(cartao);
        var cobranca = CartoesDeTeste.Cobranca();

        var execucao = CartoesDeTeste.Pagar(cobranca, cartao, fatura);

        Assert.Equal(StatusCobranca.Paga, cobranca.Status);
        Assert.Equal((cartao.UsuarioId, "001", "7899", Agora), (cobranca.PagadorUsuarioId!.Value, cobranca.CodigoBandeira, cobranca.UltimosDigitosCartao, cobranca.PagaEm!.Value));
        Assert.Equal(cobranca.CodigoAutorizacao, execucao.Autorizacao.CodigoAutorizacao);
        Assert.Matches("^[A-Z0-9]{6}$", cobranca.CodigoAutorizacao);
        Assert.Equal(0m, fatura.Total); // só o processamento lança

        Assert.Equal((fatura.Id, ReferenciaCobranca.De(cobranca.Id.Valor), 299.90m, CartoesDeTeste.Hoje, "Cafeteria Ltda"),
            (execucao.Compra.FaturaId, execucao.Compra.CobrancaId, execucao.Compra.Valor, execucao.Compra.DataCompra, execucao.Compra.Estabelecimento));

        Assert.Equal((299.90m, 0m, 299.90m, SituacaoRecebivel.Pendente, new DateOnly(2027, 1, 7)),
            (execucao.Recebivel.ValorBruto, execucao.Recebivel.Taxa, execucao.Recebivel.ValorLiquido, execucao.Recebivel.Situacao, execucao.Recebivel.DataPrevista));
        Assert.Equal((cobranca.LojistaUsuarioId, cobranca.CarteiraDestinoId), (execucao.Recebivel.LojistaUsuarioId, execucao.Recebivel.CarteiraId));

        Assert.Equal((cobranca.Id, cobranca.LojistaUsuarioId, cartao.UsuarioId, 299.90m, "7899", Agora, "Cafeteria Ltda"),
            (execucao.Evento.CobrancaId, execucao.Evento.LojistaUsuarioId, execucao.Evento.PagadorUsuarioId, execucao.Evento.Valor,
             execucao.Evento.UltimosDigitosCartao, execucao.Evento.OcorridoEm, execucao.Evento.LojistaNome));
    }

    [Fact]
    public void Pagar_CobrancaCancelada_Recusa()
    {
        var cartao = CartoesDeTeste.Cartao();
        var cobranca = CartoesDeTeste.Cobranca();
        cobranca.Cancelar(Agora, Hoje, "Cafeteria Ltda");

        var resultado = PagamentoComCartao.Executar(cobranca, cartao, CartoesDeTeste.Fatura(cartao), "Loja", CartoesDeTeste.Hoje, Guid.NewGuid(), Agora);

        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single(resultado.Erros));
    }

    // Cobrança direcionada (specs/028-notificacoes-clientes, data-model §2; R5, R6, R8; T047).

    [Fact]
    public void Emitir_ComDestinatario_Direcionada_ComEventoDeEmissao()
    {
        var lojista = UsuarioId.Novo(Agora);
        var destinatario = UsuarioId.Novo(Agora);

        var cobranca = Cobranca.Emitir(lojista, CarteiraId.Novo(Agora), ValorMonetario.Criar(250m).Valor, "Pedido", CodigoCobranca.Novo(), Agora, Hoje, "Loja Ltda", destinatario);

        Assert.True(cobranca.Direcionada);
        Assert.Equal(destinatario, cobranca.DestinatarioUsuarioId);
        var evento = cobranca.Emissao!;
        Assert.Equal((cobranca.Id, lojista, "Loja Ltda", (UsuarioId?)destinatario, 250m, Agora),
            (evento.CobrancaId, evento.LojistaUsuarioId, evento.LojistaNome, evento.DestinatarioUsuarioId, evento.Valor, evento.OcorridoEm));
    }

    [Fact]
    public void Emitir_SemDestinatario_PorLink_ComEventoSemDestinatario()
    {
        var cobranca = CartoesDeTeste.Cobranca();

        Assert.False(cobranca.Direcionada);
        Assert.Null(cobranca.Emissao!.DestinatarioUsuarioId);
    }

    [Fact]
    public void Emitir_LojistaComoDestinatario_Recusado()
    {
        var lojista = UsuarioId.Novo(Agora);

        Assert.Throws<ArgumentException>(() =>
            Cobranca.Emitir(lojista, CarteiraId.Novo(Agora), ValorMonetario.Criar(1m).Valor, "x", CodigoCobranca.Novo(), Agora, Hoje, "Loja", lojista));
    }

    [Fact]
    public void PodeSerVistaPor_PorLinkQualquerUm_DirecionadaSoLojistaEDestinataria()
    {
        var lojista = UsuarioId.Novo(Agora);
        var destinatario = UsuarioId.Novo(Agora);
        var terceiro = UsuarioId.Novo(Agora);
        var porLink = CartoesDeTeste.Cobranca(lojista: lojista);
        var direcionada = Cobranca.Emitir(lojista, CarteiraId.Novo(Agora), ValorMonetario.Criar(1m).Valor, "x", CodigoCobranca.Novo(), Agora, Hoje, "Loja", destinatario);

        Assert.True(porLink.PodeSerVistaPor(terceiro));
        Assert.Equal((true, true, false), (direcionada.PodeSerVistaPor(lojista), direcionada.PodeSerVistaPor(destinatario), direcionada.PodeSerVistaPor(terceiro)));
    }

    [Fact]
    public void MarcarPaga_DirecionadaComOutroPagador_Recusado()
    {
        var cartao = CartoesDeTeste.Cartao();
        var direcionada = Cobranca.Emitir(
            UsuarioId.Novo(Agora), CarteiraId.Novo(Agora), ValorMonetario.Criar(10m).Valor, "x", CodigoCobranca.Novo(), Agora, Hoje, "Loja", UsuarioId.Novo(Agora));

        Assert.Throws<ArgumentException>(() => CartoesDeTeste.Pagar(direcionada, cartao, CartoesDeTeste.Fatura(cartao)));
        Assert.Equal(StatusCobranca.Pendente, direcionada.Status);
    }

    // Prazo e situação efetiva (specs/030-cobrancas-recebidas, FR-001 a FR-003, FR-006; R1, R2; T003).

    private static readonly DateOnly Dia10 = new(2026, 12, 10);
    private static readonly DateOnly Dia17 = new(2026, 12, 17);
    private static readonly DateOnly Dia18 = new(2026, 12, 18);

    /// <summary>Emitida no dia 10, por padrão com 7 dias: vale até o dia 17.</summary>
    private static Cobranca Direcionada(int? prazoDias = null, UsuarioId? destinatario = null)
    {
        var (lojista, carteira, pf) = (UsuarioId.Novo(Agora), CarteiraId.Novo(Agora), destinatario ?? UsuarioId.Novo(Agora));
        var valor = ValorMonetario.Criar(250m).Valor;
        return prazoDias is { } prazo
            ? Cobranca.Emitir(lojista, carteira, valor, "Pedido", CodigoCobranca.Novo(), Agora, Dia10, "Loja Ltda", pf, prazo)
            : Cobranca.Emitir(lojista, carteira, valor, "Pedido", CodigoCobranca.Novo(), Agora, Dia10, "Loja Ltda", pf);
    }

    [Fact]
    public void Emitir_PrazoContadoDoDiaDaEmissao_PadraoSete_PorLinkSemPrazo()
    {
        Assert.Equal(Dia17, Direcionada(7).ValidaAte);
        Assert.Equal(Dia17, Direcionada().ValidaAte);
        Assert.Equal(new DateOnly(2027, 1, 9), Direcionada(30).ValidaAte);
        Assert.Null(CartoesDeTeste.Cobranca().ValidaAte);
        Assert.Throws<ArgumentOutOfRangeException>(() => Direcionada(31));
        Assert.Throws<ArgumentOutOfRangeException>(() => Direcionada(0));
    }

    [Theory]
    [InlineData(null, 7)]
    [InlineData(1, 1)]
    [InlineData(30, 30)]
    public void ValidarPrazo_DeUmATrintaOuPadrao(int? prazo, int esperado) =>
        Assert.Equal(esperado, Cobranca.ValidarPrazo(prazo).Valor);

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(-1)]
    public void ValidarPrazo_ForaDoIntervalo_ErroNoCampo(int prazo)
    {
        var erro = Assert.Single(Cobranca.ValidarPrazo(prazo).Erros);
        Assert.Equal(("prazoDias", "Informe um prazo de 1 a 30 dias."), (erro.Campo, erro.Mensagem));
    }

    [Fact]
    public void StatusEm_ExpiradaSoDepoisDoUltimoDia_SemMudarOGravado()
    {
        var cobranca = Direcionada();

        Assert.Equal((StatusCobranca.Pendente, StatusCobranca.Expirada), (cobranca.StatusEm(Dia17), cobranca.StatusEm(Dia18)));
        Assert.Equal(StatusCobranca.Pendente, cobranca.Status);
        Assert.Equal(StatusCobranca.Pendente, CartoesDeTeste.Cobranca().StatusEm(Dia18.AddYears(5)));
    }

    [Fact]
    public void StatusEm_PagaECancelada_NaoMudamDepoisDoPrazo()
    {
        var cancelada = Direcionada();
        cancelada.Cancelar(Agora, Dia17, "Cafeteria Ltda");
        var cartao = CartoesDeTeste.Cartao();
        var paga = Direcionada(destinatario: cartao.UsuarioId);
        CartoesDeTeste.Pagar(paga, cartao, CartoesDeTeste.Fatura(cartao));

        Assert.Equal((StatusCobranca.Cancelada, StatusCobranca.Paga), (cancelada.StatusEm(Dia18), paga.StatusEm(Dia18)));
    }

    [Fact]
    public void Cancelar_Vencida_NaoPendente_SemAlterar()
    {
        var cobranca = Direcionada();

        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single(cobranca.Cancelar(Agora, Dia18, "Cafeteria Ltda").Erros));
        Assert.Equal((StatusCobranca.Pendente, (DateTimeOffset?)null), (cobranca.Status, cobranca.CanceladaEm));
        Assert.Equal("Esta cobrança não está mais pendente.", ErrosCobranca.NaoPendente.Mensagem);
    }

    // Recusa pela destinatária (specs/030-cobrancas-recebidas, US3; FR-018 a FR-021; T032).

    [Fact]
    public void Recusar_NoUltimoDia_Recusada_ComDataEEvento()
    {
        var cobranca = Direcionada();

        Assert.True(cobranca.Recusar(Agora, Dia17, "Ana Souza").Sucesso);

        Assert.Equal((StatusCobranca.Recusada, (DateTimeOffset?)Agora), (cobranca.Status, cobranca.RecusadaEm));
        var evento = Assert.IsType<CobrancaRecusada>(cobranca.Encerramento);
        Assert.Equal(
            (cobranca.Id, cobranca.LojistaUsuarioId, cobranca.DestinatarioUsuarioId!.Value, "Ana Souza", cobranca.Valor, Agora),
            (evento.CobrancaId, evento.LojistaUsuarioId, evento.DestinatarioUsuarioId, evento.DestinatarioNome, evento.Valor, evento.OcorridoEm));
        Assert.Equal(7, evento.EventoId.Valor.Version);
    }

    [Fact]
    public void Recusar_VencidaOuJaEncerrada_NaoPendente_SemEvento()
    {
        var vencida = Direcionada();
        var cancelada = Direcionada();
        cancelada.Cancelar(Agora, Dia17, "Cafeteria Ltda");

        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single(vencida.Recusar(Agora, Dia18, "Ana Souza").Erros));
        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single(cancelada.Recusar(Agora, Dia17, "Ana Souza").Erros));
        Assert.Equal(((DateTimeOffset?)null, (DateTimeOffset?)null), (vencida.RecusadaEm, cancelada.RecusadaEm));
        Assert.Null(vencida.Encerramento);
    }

    [Fact]
    public void Recusar_PorLink_NaoSeAplica()
    {
        Assert.Throws<InvalidOperationException>(() => CartoesDeTeste.Cobranca().Recusar(Agora, Dia17, "Ana Souza"));
    }

    // Expiração registrada pela rotina (specs/030-cobrancas-recebidas, US5; FR-004; T049).

    [Fact]
    public void Expirar_SoAPendenteVencida_UmaVez()
    {
        var cobranca = Direcionada();

        Assert.False(cobranca.Expirar(Agora, Dia17, "Ana Souza")); // último dia
        Assert.Equal((StatusCobranca.Pendente, (DateTimeOffset?)null), (cobranca.Status, cobranca.ExpiradaEm));
        Assert.Null(cobranca.Encerramento);

        Assert.True(cobranca.Expirar(Agora, Dia18, "Ana Souza"));
        Assert.Equal((StatusCobranca.Expirada, (DateTimeOffset?)Agora), (cobranca.Status, cobranca.ExpiradaEm));
        var evento = Assert.IsType<CobrancaExpirada>(cobranca.Encerramento);
        Assert.Equal((cobranca.Id, "Ana Souza", Dia17, Agora), (evento.CobrancaId, evento.DestinatarioNome, evento.ValidaAte, evento.OcorridoEm));

        Assert.False(cobranca.Expirar(Agora, Dia18, "Ana Souza"));
        Assert.Same(evento, cobranca.Encerramento);
    }

    [Fact]
    public void Expirar_EncerradaOuPorLink_NaoMuda()
    {
        var recusada = Direcionada();
        recusada.Recusar(Agora, Dia17, "Ana Souza");
        var porLink = CartoesDeTeste.Cobranca();

        Assert.False(recusada.Expirar(Agora, Dia18, "Ana Souza"));
        Assert.False(porLink.Expirar(Agora, Dia18.AddYears(5), "Ana Souza"));
        Assert.Equal((StatusCobranca.Recusada, StatusCobranca.Pendente), (recusada.Status, porLink.Status));
    }

    [Fact]
    public void Recusada_NaoMudaDepoisDoPrazo_NemPodeSerCancelada()
    {
        var cobranca = Direcionada();
        cobranca.Recusar(Agora, Dia17, "Ana Souza");

        Assert.Equal(StatusCobranca.Recusada, cobranca.StatusEm(Dia18));
        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single(cobranca.Cancelar(Agora, Dia17, "Cafeteria Ltda").Erros));
    }
}
