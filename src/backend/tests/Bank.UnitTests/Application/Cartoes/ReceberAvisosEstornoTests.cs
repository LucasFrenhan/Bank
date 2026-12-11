using System.Text.Json;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Estornos;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>Reação de Cobranças que só grava as chamadas, na ordem.</summary>
internal sealed class ReacaoGravada(List<string> chamadas) : IReacaoEstorno
{
    public List<DecisaoEstorno> Decisoes { get; } = [];

    public Task PrepararAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken)
    {
        chamadas.Add("preparar");
        return Task.CompletedTask;
    }

    public Task ConcluirAsync(DecisaoEstorno decisao, CancellationToken cancellationToken)
    {
        chamadas.Add("concluir");
        Decisoes.Add(decisao);
        return Task.CompletedTask;
    }
}

/// <summary>Compra paga com cartão e o estorno dela, para os testes das decisões da bandeira.</summary>
internal static class CenarioEstorno
{
    public static async Task<(CompraCartao Compra, AutorizacaoBandeiraId Autorizacao)> CompraPagaAsync(BancoCartoes banco, decimal valor = 200m)
    {
        var (pf, cartao, dados) = banco.CriarPfComCartao();
        var compra = await banco.PagarComCartaoAsync(pf, cartao, dados, banco.CriarCobranca(banco.CriarPj(), valor));
        banco.Saida.Eventos.Clear();
        return (compra, banco.Autorizacoes.Single(a => a.Id == compra.AutorizacaoId).AutorizacaoBandeiraId!.Value);
    }

    /// <summary>Pede o estorno e, se <paramref name="enviado"/>, grava o envio como o consumidor de <c>estorno-solicitado</c>.</summary>
    public static async Task<Estorno> SolicitarAsync(BancoCartoes banco, CompraCartao compra, bool enviado = true)
    {
        await banco.IniciarAsync(default);
        var resultado = await banco.EstornosCartoes().SolicitarAsync(compra.CobrancaId, Guid.NewGuid(), default);
        await banco.ConfirmarAsync(default);
        Assert.True(resultado.Sucesso);
        banco.Saida.Eventos.Clear();
        var estorno = banco.Estornos.Single(e => e.Id.Valor == resultado.Valor.Estorno.Id.Valor);
        if (enviado)
        {
            Assert.True(estorno.MarcarEnviado(EstornoBandeiraId.De(Guid.NewGuid()), banco.Relogio.Agora).Sucesso);
        }

        return estorno;
    }

    /// <summary>
    /// Crédito de estorno de <paramref name="valor"/> na <paramref name="fatura"/>, de uma compra de outra fatura (como o
    /// estorno de uma parcela já paga).
    /// </summary>
    public static LancamentoFatura Creditar(BancoCartoes banco, Cartao cartao, Fatura fatura, decimal valor)
    {
        var (_, parcelas) = Bank.UnitTests.Domain.Cartoes.AplicacaoEstornoTests.Comprar(
            cartao, PlanoParcelamento.AVista(valor), Bank.UnitTests.Domain.Cartoes.AplicacaoEstornoTests.Abrir(cartao, 2026, 11));
        var credito = fatura.Registrar(LancamentoFatura.CreditoEstorno(fatura, parcelas[0].Lancamento, EstornoId.Novo(banco.Relogio.Agora), banco.Relogio.Agora));
        banco.LancamentosFatura.Add(credito);
        return credito;
    }
}

/// <summary>
/// Avisos de decisão de estorno da bandeira (specs/027-pagamento-parcial-estorno, FR-012, FR-015, FR-019; research R5 a
/// R7; T055): aplicação nas faturas, liberação de limite, ordem dos bloqueios com Cobranças, avisos repetidos, aprovação
/// tardia, recusa só do estorno em andamento e confirmação de recebimento só depois do commit.
/// </summary>
public sealed class ReceberAvisosEstornoTests : IDisposable
{
    private readonly BancoCartoes _banco = new();
    private readonly List<string> _chamadas = [];
    private readonly ReacaoGravada _reacao;

    public ReceberAvisosEstornoTests() => _reacao = new ReacaoGravada(_chamadas);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private Task<DesfechoAvisoEstorno> ProcessarAsync(AvisoEstornoDaBandeira aviso) => _banco.ReceberAvisoEstorno(_reacao).ProcessarAsync(aviso, Ct);

    private AvisoEstornoDaBandeira Aviso(string tipo, AutorizacaoBandeiraId autorizacao, EstornoBandeiraId? estorno = null, string? motivo = null) =>
        _banco.BandeiraExterna.Avisar(tipo, autorizacao, estorno ?? EstornoBandeiraId.De(Guid.NewGuid()), _banco.Relogio.Agora, motivo);

    [Fact]
    public async Task Aprovado_AplicaNaFatura_LiberaLimite_NaOrdemDosBloqueios()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        _banco.AoBloquear = () => _chamadas.Add("bloquear");

        var desfecho = await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, estorno.EstornoBandeiraId));

        Assert.Equal(DesfechoAvisoEstorno.Processado, desfecho);
        Assert.Equal(["preparar", "bloquear", "concluir"], _chamadas);
        Assert.Equal(SituacaoEstorno.Aprovado, estorno.Estado);
        var lancamento = Assert.Single(_banco.LancamentosFatura, l => l.Tipo == TipoLancamentoFatura.Estorno);
        Assert.Equal((-200m, estorno.Id), (lancamento.Valor, lancamento.EstornoId));
        Assert.Equal(0m, _banco.Faturas.Single(f => f.Id == lancamento.FaturaId).Total);
        var evento = Assert.Single(_banco.Saida.Eventos);
        Assert.Equal("cartoes.limite-liberado", evento.Tipo);
        var corpo = JsonDocument.Parse(evento.Payload).RootElement;
        Assert.Equal((estorno.Id.Valor, 200m), (corpo.GetProperty("liberacaoId").GetGuid(), corpo.GetProperty("valor").GetDecimal()));
        var decisao = Assert.Single(_reacao.Decisoes);
        Assert.Equal((EstadoEstorno.Aprovado, false, compra.CobrancaId, estorno.Id.Valor), (decisao.Estado, decisao.Tardia, decisao.Cobranca, decisao.Estorno.Valor));
        Assert.Equal(ResultadoAvisoEstorno.Aplicado, Assert.Single(_banco.AvisosEstorno).Resultado);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cartoes.estornos" && m.Tags["resultado"] == "aprovado");
    }

    [Fact]
    public async Task Aprovado_CompraEmFaturaPaga_SoCredito_SemLiberacaoNaHora()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        var paga = _banco.Faturas.Single();
        paga.Liberar(new DateOnly(2026, 12, 8), _banco.Relogio.Agora);
        Assert.True(paga.Pagar(new DateOnly(2026, 12, 9), 0m, Guid.NewGuid(), _banco.Relogio.Agora).Sucesso);
        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 9, 15, 0, 0, TimeSpan.Zero);

        await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, estorno.EstornoBandeiraId));

        var credito = Assert.Single(_banco.LancamentosFatura, l => l.Tipo == TipoLancamentoFatura.CreditoEstorno);
        var deHoje = _banco.Faturas.Single(f => f.Id == credito.FaturaId);
        Assert.Equal((new DateOnly(2027, 1, 1), 200m), (deHoje.Competencia, deHoje.Creditos));
        Assert.Empty(_banco.Saida.Eventos); // o crédito libera limite só na apuração (R4)
        Assert.Single(_reacao.Decisoes);
    }

    [Fact]
    public async Task IniciadoPelaBandeira_SemEstornoNoBank_CriaAprovado()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var idNaBandeira = EstornoBandeiraId.De(Guid.NewGuid());

        await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, idNaBandeira));

        var estorno = Assert.Single(_banco.Estornos);
        Assert.Equal((OrigemDoEstorno.Bandeira, SituacaoEstorno.Aprovado, idNaBandeira, compra.Id), (estorno.Origem, estorno.Estado, estorno.EstornoBandeiraId!.Value, estorno.CompraId));
        Assert.Equal(OrigemEstorno.Bandeira, Assert.Single(_reacao.Decisoes).Origem);
    }

    [Fact]
    public async Task OutraAprovacao_CompraJaEstornada_Ignorada_SemNovoEstorno()
    {
        var (_, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao));
        var lancamentos = _banco.LancamentosFatura.Count;

        Assert.Equal(DesfechoAvisoEstorno.Processado, await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao)));

        Assert.Single(_banco.Estornos);
        Assert.Equal(ResultadoAvisoEstorno.Ignorado, _banco.AvisosEstorno[^1].Resultado);
        Assert.Equal(lancamentos, _banco.LancamentosFatura.Count);
        Assert.Single(_reacao.Decisoes);
    }

    [Theory]
    [InlineData("cartao-cancelado", "cartao-cancelado")]
    [InlineData(null, ReceberAvisoEstorno.MotivoPadrao)]
    public async Task Recusado_GuardaOMotivo_SemLancamentos(string? motivo, string esperado)
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);

        await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Recusado, autorizacao, estorno.EstornoBandeiraId, motivo));

        Assert.Equal((SituacaoEstorno.Recusado, esperado), (estorno.Estado, estorno.Motivo));
        Assert.DoesNotContain(_banco.LancamentosFatura, l => l.EstornoId is not null);
        Assert.Equal(EstadoEstorno.Recusado, Assert.Single(_reacao.Decisoes).Estado);
        Assert.Empty(_banco.Saida.Eventos);
    }

    [Fact]
    public async Task AvisoRepetido_IgnoradoPeloId()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        var aviso = Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, estorno.EstornoBandeiraId);

        Assert.Equal(DesfechoAvisoEstorno.Processado, await ProcessarAsync(aviso));
        Assert.Equal(DesfechoAvisoEstorno.JaProcessado, await ProcessarAsync(aviso));

        Assert.Single(_banco.AvisosEstorno);
        Assert.Single(_banco.LancamentosFatura, l => l.Tipo == TipoLancamentoFatura.Estorno);
        Assert.Single(_reacao.Decisoes);
    }

    [Fact]
    public async Task AvisoGravadoPorOutraInstancia_JaProcessado()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        _banco.ConfirmacoesCartoes.Enqueue(ResultadoGravacaoCartoes.AvisoDuplicado);

        Assert.Equal(DesfechoAvisoEstorno.JaProcessado, await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, estorno.EstornoBandeiraId)));
        Assert.Empty(_banco.AvisosEstorno);
    }

    [Fact]
    public async Task AprovacaoDeExpirado_Tardia()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        Assert.True(estorno.Expirar(_banco.Relogio.Agora).Sucesso);

        await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, estorno.EstornoBandeiraId));

        Assert.Equal(SituacaoEstorno.Aprovado, estorno.Estado);
        Assert.True(Assert.Single(_reacao.Decisoes).Tardia);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cartoes.estornos" && m.Tags["resultado"] == "aprovado-tardio");
    }

    [Fact]
    public async Task AprovacaoDoExpiradoComOutroEmAndamento_ConcluiOEmAndamento()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var primeiro = await CenarioEstorno.SolicitarAsync(_banco, compra);
        Assert.True(primeiro.Expirar(_banco.Relogio.Agora).Sucesso);
        _banco.Relogio.Agora = _banco.Relogio.Agora.AddMinutes(1);
        var segundo = await CenarioEstorno.SolicitarAsync(_banco, compra);

        await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, primeiro.EstornoBandeiraId));

        Assert.Equal((SituacaoEstorno.Expirado, SituacaoEstorno.Aprovado), (primeiro.Estado, segundo.Estado));
        var decisao = Assert.Single(_reacao.Decisoes);
        Assert.Equal((segundo.Id.Valor, false), (decisao.Estorno.Valor, decisao.Tardia));
    }

    [Fact]
    public async Task AprovacaoDoExpiradoComOutroAindaNaoEnviado_NaoReusaOIdDaBandeira()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var primeiro = await CenarioEstorno.SolicitarAsync(_banco, compra);
        Assert.True(primeiro.Expirar(_banco.Relogio.Agora).Sucesso);
        _banco.Relogio.Agora = _banco.Relogio.Agora.AddMinutes(1);
        var segundo = await CenarioEstorno.SolicitarAsync(_banco, compra, enviado: false);

        await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, primeiro.EstornoBandeiraId));

        Assert.Equal((SituacaoEstorno.Aprovado, (EstornoBandeiraId?)null), (segundo.Estado, segundo.EstornoBandeiraId));
        Assert.NotNull(primeiro.EstornoBandeiraId);
    }

    [Fact]
    public async Task RecusaDeOutroId_Ignorada()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);

        Assert.Equal(DesfechoAvisoEstorno.Processado, await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Recusado, autorizacao)));

        Assert.Equal(SituacaoEstorno.AguardandoBandeira, estorno.Estado);
        Assert.Equal(ResultadoAvisoEstorno.Ignorado, Assert.Single(_banco.AvisosEstorno).Resultado);
        Assert.Empty(_reacao.Decisoes);
    }

    [Fact]
    public async Task RecusaAntesDeGravarOEnvio_Adiada()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra, enviado: false);

        Assert.Equal(DesfechoAvisoEstorno.Adiado, await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Recusado, autorizacao)));

        Assert.Equal(SituacaoEstorno.AguardandoBandeira, estorno.Estado);
        Assert.Empty(_banco.AvisosEstorno);
        Assert.Equal(1, _banco.Desfeitas);
    }

    [Fact]
    public async Task CompraDesconhecida_GravadaSemEfeito()
    {
        Assert.Equal(DesfechoAvisoEstorno.Processado, await ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, AutorizacaoBandeiraId.De(Guid.NewGuid()))));

        Assert.Equal(ResultadoAvisoEstorno.CompraDesconhecida, Assert.Single(_banco.AvisosEstorno).Resultado);
        Assert.Empty(_chamadas);
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cartoes.estornos_desconhecidos");
    }

    [Fact]
    public async Task GravacaoQueFalha_LancaParaNaoConfirmar()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        _banco.ConfirmacoesCartoes.Enqueue(ResultadoGravacaoCartoes.ChaveDuplicada);

        await Assert.ThrowsAsync<InvalidOperationException>(() => ProcessarAsync(Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, estorno.EstornoBandeiraId)));
    }

    [Fact]
    public async Task Rodada_ConfirmaSoOQueFoiGravado_FalhaEAdiadoVoltamNaProximaBusca()
    {
        var (compra, autorizacao) = await CenarioEstorno.CompraPagaAsync(_banco);
        var (outraCompra, outraAutorizacao) = await CenarioEstorno.CompraPagaAsync(_banco, 80m);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        await CenarioEstorno.SolicitarAsync(_banco, outraCompra, enviado: false);
        var aprovado = Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao, estorno.EstornoBandeiraId);
        var adiado = Aviso(AvisoEstornoDaBandeira.Recusado, outraAutorizacao);
        var desconhecida = Aviso(AvisoEstornoDaBandeira.Aprovado, AutorizacaoBandeiraId.De(Guid.NewGuid()));
        var falhar = false;
        var servicos = new ServiceCollection()
            .AddSingleton<IBandeira>(_banco.BandeiraExterna)
            .AddScoped(_ => falhar ? throw new InvalidOperationException("Falha de teste.") : _banco.ReceberAvisoEstorno(_reacao));
        await using var provedor = servicos.BuildServiceProvider();
        var hospedado = new AvisosEstornoHospedado(
            provedor.GetRequiredService<IServiceScopeFactory>(), Options.Create(new CartoesOptions()), new LoggerCapturado<AvisosEstornoHospedado>());

        // O aviso de uma compra desconhecida é gravado e confirmado como os demais processados; o adiado não.
        await hospedado.RodadaAsync(10, Ct);

        Assert.Equal([aprovado.AvisoId, desconhecida.AvisoId], _banco.BandeiraExterna.AvisosConfirmados);
        Assert.Equal([adiado.AvisoId], _banco.BandeiraExterna.Avisos.Select(a => a.AvisoId));
        Assert.All(_banco.BandeiraExterna.AvisosConfirmados, id => Assert.Contains(_banco.AvisosEstorno, a => a.AvisoId == id));

        falhar = true;
        var depois = Aviso(AvisoEstornoDaBandeira.Aprovado, autorizacao);
        await hospedado.RodadaAsync(10, Ct);

        Assert.Equal(2, _banco.BandeiraExterna.AvisosConfirmados.Count);
        Assert.Contains(_banco.BandeiraExterna.Avisos, a => a.AvisoId == depois.AvisoId);
    }
}
