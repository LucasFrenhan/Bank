using System.Text.Json;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>
/// Pedido de estorno pelo cobrador no contrato de Cartões (specs/027-pagamento-parcial-estorno, FR-009 a FR-014; research
/// R5, R7; T054): prazo com o 30º dia incluso, um estorno ativo por compra, nova solicitação depois de recusa ou expiração,
/// idempotência pela chave e o evento <c>cartoes.estorno-solicitado</c> no outbox.
/// </summary>
public sealed class EstornosCartoesTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    /// <summary>Compra paga com cartão às 12h de Brasília do dia do relógio, com o outbox limpo.</summary>
    private async Task<(CompraCartao Compra, ReferenciaCobranca Cobranca)> CompraPagaAsync(decimal valor = 200m)
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();
        var cobranca = _banco.CriarCobranca(_banco.CriarPj(), valor);
        var compra = await _banco.PagarComCartaoAsync(pf, cartao, dados, cobranca);
        _banco.Saida.Eventos.Clear();
        return (compra, compra.CobrancaId);
    }

    private async Task<Resultado<EstornoSolicitado>> SolicitarAsync(ReferenciaCobranca cobranca, Guid? chave = null)
    {
        await _banco.IniciarAsync(Ct);
        var resultado = await _banco.EstornosCartoes().SolicitarAsync(cobranca, chave ?? Guid.NewGuid(), Ct);
        await _banco.ConfirmarAsync(Ct);
        return resultado;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public async Task DentroDoPrazo_AguardandoBandeira_ComEventoNoOutbox(int dias)
    {
        var (compra, cobranca) = await CompraPagaAsync();
        _banco.Relogio.Agora = _banco.Relogio.Agora.AddDays(dias);

        var resultado = await SolicitarAsync(cobranca);

        Assert.True(resultado.Sucesso);
        Assert.False(resultado.Valor.Repetido);
        Assert.Equal((EstadoEstorno.AguardandoBandeira, OrigemEstorno.Cobrador, cobranca), (resultado.Valor.Estorno.Estado, resultado.Valor.Estorno.Origem, resultado.Valor.Estorno.Cobranca));
        var estorno = Assert.Single(_banco.Estornos);
        Assert.Equal((compra.Id, compra.Total, estorno.Id.Valor), (estorno.CompraId, estorno.Valor, resultado.Valor.Estorno.Id.Valor));
        var evento = Assert.Single(_banco.Saida.Eventos);
        Assert.Equal(("cartoes.estorno-solicitado", 1), (evento.Tipo, evento.Versao));
        var corpo = JsonDocument.Parse(evento.Payload).RootElement;
        Assert.Equal(estorno.Id.Valor, corpo.GetProperty("estornoId").GetGuid());
        var autorizacao = _banco.Autorizacoes.Single(a => a.Id == compra.AutorizacaoId);
        Assert.Equal(autorizacao.AutorizacaoBandeiraId!.Value.Valor, corpo.GetProperty("autorizacaoBandeiraId").GetGuid());
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cartoes.estornos" && m.Tags["origem"] == "cobrador" && m.Tags["resultado"] == "solicitado");
    }

    [Fact]
    public async Task ForaDoPrazo_PrazoEstornoEncerrado()
    {
        var (_, cobranca) = await CompraPagaAsync();
        _banco.Relogio.Agora = _banco.Relogio.Agora.AddDays(31);

        Assert.Equal(ErrosCartoes.PrazoEstornoEncerrado, Assert.Single((await SolicitarAsync(cobranca)).Erros));
        Assert.Equal(ErrosCartoes.PrazoEstornoEncerrado, await _banco.EstornosCartoes().VerificarAsync(cobranca, Ct));
        Assert.Empty(_banco.Estornos);
        Assert.Empty(_banco.Saida.Eventos);
    }

    [Fact]
    public async Task PrazoConfiguravel()
    {
        var (_, cobranca) = await CompraPagaAsync();
        _banco.Opcoes.PrazoEstornoDias = 5;
        _banco.Relogio.Agora = _banco.Relogio.Agora.AddDays(6);

        Assert.Equal(ErrosCartoes.PrazoEstornoEncerrado, Assert.Single((await SolicitarAsync(cobranca)).Erros));
    }

    [Fact]
    public async Task CobrancaNaoPagaComCartao_NaoEstornavel()
    {
        await CompraPagaAsync();
        var outra = ReferenciaCobranca.Novo(_banco.Relogio.Agora);

        Assert.Equal(ErrosCartoes.CobrancaNaoEstornavel, Assert.Single((await SolicitarAsync(outra)).Erros));
        Assert.Equal(ErrosCartoes.CobrancaNaoEstornavel, await _banco.EstornosCartoes().VerificarAsync(outra, Ct));
    }

    [Fact]
    public async Task EstornoAtivo_JaExistente_MesmaChaveRepetido()
    {
        var (_, cobranca) = await CompraPagaAsync();
        var chave = Guid.NewGuid();
        var primeiro = await SolicitarAsync(cobranca, chave);
        _banco.Saida.Eventos.Clear();

        var repetido = await SolicitarAsync(cobranca, chave);
        var outro = await SolicitarAsync(cobranca);

        Assert.True(repetido.Valor.Repetido);
        Assert.Equal(primeiro.Valor.Estorno, repetido.Valor.Estorno);
        Assert.Equal(ErrosCartoes.EstornoJaExistente, Assert.Single(outro.Erros));
        Assert.Equal(ErrosCartoes.EstornoJaExistente, await _banco.EstornosCartoes().VerificarAsync(cobranca, Ct));
        Assert.Single(_banco.Estornos);
        Assert.Empty(_banco.Saida.Eventos);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DepoisDeRecusaOuExpiracao_NovaSolicitacao(bool recusado)
    {
        var (_, cobranca) = await CompraPagaAsync();
        await SolicitarAsync(cobranca);
        var anterior = _banco.Estornos[0];
        Assert.True(recusado
            ? anterior.Recusar("cartao-cancelado", _banco.Relogio.Agora).Sucesso
            : anterior.Expirar(_banco.Relogio.Agora).Sucesso);
        Assert.Null(await _banco.EstornosCartoes().VerificarAsync(cobranca, Ct));

        _banco.Relogio.Agora = _banco.Relogio.Agora.AddMinutes(1);
        var novo = await SolicitarAsync(cobranca);

        Assert.True(novo.Sucesso);
        Assert.Equal(2, _banco.Estornos.Count);
        var maisRecente = (await _banco.EstornosCartoes().ObterAsync([cobranca], Ct))[cobranca];
        Assert.Equal((novo.Valor.Estorno.Id, EstadoEstorno.AguardandoBandeira), (maisRecente.Id, maisRecente.Estado));
    }

    [Fact]
    public async Task Obter_SoAsCobrancasComEstorno()
    {
        var (_, cobranca) = await CompraPagaAsync();
        var (_, semEstorno) = await CompraPagaAsync(50m);
        await SolicitarAsync(cobranca);

        var obtidos = await _banco.EstornosCartoes().ObterAsync([cobranca, semEstorno], Ct);

        Assert.Equal([cobranca], obtidos.Keys);
        Assert.Empty(await _banco.EstornosCartoes().ObterAsync([], Ct));
    }

    [Fact]
    public async Task SemTransacao_Lanca()
    {
        var (_, cobranca) = await CompraPagaAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => _banco.EstornosCartoes().SolicitarAsync(cobranca, Guid.NewGuid(), Ct));
    }
}
