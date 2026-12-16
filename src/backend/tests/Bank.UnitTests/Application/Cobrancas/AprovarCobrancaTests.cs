using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.UnitTests.Application.Cartoes;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cobrancas;

/// <summary>
/// Aprovação da cobrança direcionada com o cartão da destinatária (specs/028-notificacoes-clientes, US5; FR-031, FR-032;
/// R7; T063), com Cartões pelo dublê do contrato. A decisão com o cartão do titular é testada em
/// <see cref="PagamentosCartoesTests"/>.
/// </summary>
public sealed class AprovarCobrancaTests : IDisposable
{
    private readonly BancoCartoes _banco = new();
    private readonly PagamentosCartoesFalsos _cartoes = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private Task<Resultado<CobrancaPagaComCartao>> AprovarAsync(UsuarioId quem, string? cobrancaId, string? chave = null, int? parcelas = null) =>
        new AprovarCobranca(_banco, _banco, _cartoes, _banco, _banco, _banco.Calendario, _banco.Relogio, new LoggerCapturado<AprovarCobranca>())
            .ExecutarAsync(new AprovarCobrancaComando(quem, cobrancaId, chave ?? Guid.NewGuid().ToString(), parcelas), Ct);

    private (UsuarioComCarteira Pf, Cobranca Cobranca) Direcionada(decimal valor = 299.90m)
    {
        var pf = _banco.CriarPf();
        return (pf, _banco.CriarCobranca(_banco.CriarPj(), valor, pf.Id));
    }

    [Fact]
    public async Task Aprovada_PagaPelaDestinataria_ComEventoECartaoDoTitular()
    {
        var (pf, cobranca) = Direcionada(300m);

        var resultado = (await AprovarAsync(pf.Id, cobranca.Id.ToString(), parcelas: 2)).Valor;

        Assert.False(resultado.Replay);
        Assert.Equal((StatusCobranca.Paga, (UsuarioId?)pf.Id), (cobranca.Status, cobranca.PagadorUsuarioId));
        Assert.Equal(pf.Id, Assert.Single(_banco.Eventos).PagadorUsuarioId);
        var pedido = Assert.Single(_cartoes.PedidosTitular);
        Assert.Equal((pf.Id, 300m, 2, "Cafeteria Ltda"), (pedido.PagadorUsuarioId, pedido.Valor, pedido.Parcelas, pedido.Estabelecimento));
        Assert.Empty(_cartoes.Pedidos);
    }

    [Fact]
    public async Task ChaveEIdentificadorInvalidos_ErrosPorCampo()
    {
        var resultado = await AprovarAsync(_banco.CriarPf().Id, "x", chave: "y");

        Assert.Equal([Entradas.CampoChave, ConsultarCobranca.CampoIdentificador], resultado.Erros.Select(e => e.Campo));
    }

    [Fact]
    public async Task ParcelasForaDasRegras_ErroNoCampo_SemAutorizar()
    {
        var (pf, cobranca) = Direcionada(50m);

        var erro = Assert.Single((await AprovarAsync(pf.Id, cobranca.Id.ToString(), parcelas: 2)).Erros);

        Assert.Equal("parcelas", erro.Campo);
        Assert.Empty(_cartoes.PedidosTitular);
    }

    [Fact]
    public async Task InexistentePorLinkOuDeOutra_NaoEncontrada()
    {
        var (_, direcionada) = Direcionada();
        var outra = _banco.CriarPf();
        var porLink = _banco.CriarCobranca(_banco.CriarPj());

        foreach (var id in new[] { Guid.NewGuid().ToString(), porLink.Id.ToString(), direcionada.Id.ToString() })
        {
            Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await AprovarAsync(outra.Id, id)).Erros));
        }

        Assert.Empty(_cartoes.PedidosTitular);
    }

    [Fact]
    public async Task NaoPendente_NaoPendente()
    {
        var (pf, cobranca) = Direcionada();
        cobranca.Cancelar(_banco.Relogio.Agora, CartoesDeTeste.Hoje, "Cafeteria Ltda");

        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single((await AprovarAsync(pf.Id, cobranca.Id.ToString())).Erros));
    }

    [Fact]
    public async Task Recusa_GravaUltimaRecusa_ECobrancaPendente()
    {
        var (pf, cobranca) = Direcionada();
        var em = _banco.Relogio.Agora;
        _cartoes.Proxima = PagamentosCartoesFalsos.Recusa(MotivoRecusa.SemCartao, em);

        var resultado = await AprovarAsync(pf.Id, cobranca.Id.ToString());

        Assert.Equal(ErrosCartoes.SemCartao, Assert.Single(resultado.Erros));
        Assert.Equal((StatusCobranca.Pendente, (MotivoRecusa?)MotivoRecusa.SemCartao), (cobranca.Status, cobranca.UltimaRecusaMotivo));
        Assert.Empty(_banco.Eventos);
    }

    [Fact]
    public async Task MesmaChave_Replay_EDivergencias()
    {
        var (pf, cobranca) = Direcionada(300m);
        var outra = _banco.CriarCobranca(_banco.CriarPj(), 300m, pf.Id);
        var chave = Guid.NewGuid().ToString();
        await AprovarAsync(pf.Id, cobranca.Id.ToString(), chave, parcelas: 2);

        var repetido = await AprovarAsync(pf.Id, cobranca.Id.ToString(), chave, parcelas: 2);

        Assert.True(repetido.Valor.Replay);
        Assert.Single(_cartoes.PedidosTitular);
        Assert.Equal(ErrosIdempotencia.Divergente, Assert.Single((await AprovarAsync(pf.Id, cobranca.Id.ToString(), chave, parcelas: 3)).Erros));
        Assert.Equal(ErrosIdempotencia.Divergente, Assert.Single((await AprovarAsync(pf.Id, outra.Id.ToString(), chave, parcelas: 2)).Erros));
    }

    // Prazo (specs/030-cobrancas-recebidas, US5, cenários 1 e 2; R3; T005). Emitida em 24/11 com 7 dias: vale até 01/12.

    private static readonly DateTimeOffset UltimoDiaAs23 = new(2026, 12, 2, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DiaSeguinte = new(2026, 12, 2, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task UltimoDiaAs23_Aprova_DiaSeguinte_NaoPendenteSemChamarCartoes()
    {
        var (pf, cobranca) = Direcionada();
        var outra = _banco.CriarCobranca(_banco.CriarPj(), 10m, pf.Id);

        _banco.Relogio.Agora = UltimoDiaAs23;
        Assert.True((await AprovarAsync(pf.Id, cobranca.Id.ToString())).Sucesso);

        _banco.Relogio.Agora = DiaSeguinte;
        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single((await AprovarAsync(pf.Id, outra.Id.ToString())).Erros));
        Assert.Single(_cartoes.PedidosTitular);
        Assert.Equal(StatusCobranca.Pendente, outra.Status);
    }

    [Fact]
    public async Task PedidoAntesDaMeiaNoite_BloqueioDepois_Aprova()
    {
        var (pf, cobranca) = Direcionada();
        _banco.Relogio.Agora = UltimoDiaAs23;
        _banco.AoBloquear = () => _banco.Relogio.Agora = DiaSeguinte;

        Assert.True((await AprovarAsync(pf.Id, cobranca.Id.ToString())).Sucesso);
        Assert.Equal(StatusCobranca.Paga, cobranca.Status);
    }

    [Fact]
    public async Task ReenvioDepoisDoPrazo_DevolveOPagamentoOriginal()
    {
        var (pf, cobranca) = Direcionada();
        var chave = Guid.NewGuid().ToString();
        await AprovarAsync(pf.Id, cobranca.Id.ToString(), chave);
        _banco.Relogio.Agora = DiaSeguinte;

        Assert.True((await AprovarAsync(pf.Id, cobranca.Id.ToString(), chave)).Valor.Replay);
    }
}
