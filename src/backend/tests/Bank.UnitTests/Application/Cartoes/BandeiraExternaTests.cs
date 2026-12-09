using Bank.UnitTests.Application.Transferencias;
using System.Text.Json;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Faturas;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>
/// Pagamento decidido pela bandeira externa (specs/025-bandeira-externa, US1 e US2; T048, T064): conferência local,
/// pendente, tradução dos motivos, cópia do limite, evento, chave UUIDv5 e indisponibilidade.
/// </summary>
public sealed class PagamentoPelaBandeiraTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private PagamentosCartoes Pagamentos() => _banco.PagamentosCartoes();

    private DadosCartaoInformados Dados(Cartao cartao, DadosDerivados dados, string? cvv = null) =>
        Pagamentos().ValidarDados("LUCAS", dados.Numero.Valor, cartao.Validade.ToString(), cvv ?? dados.Cvv.Valor).Valor;

    private static PedidoAutorizacao Pedido(UsuarioId pagador, DadosCartaoInformados dados, decimal valor = 300m, Guid? chave = null) =>
        new(pagador, dados, ReferenciaCobranca.Novo(CartoesDeTeste.Agora), valor, "Café", "Cafeteria Ltda", chave ?? Guid.NewGuid());

    private async Task<DecisaoBandeira> AutorizarAsync(PedidoAutorizacao pedido)
    {
        await _banco.IniciarAsync(Ct);
        var decisao = await Pagamentos().AutorizarAsync(pedido, Ct);
        await _banco.ConfirmarAsync(Ct);
        return decisao;
    }

    [Fact]
    public async Task DadosQueNaoConferem_CartaoNaoAutorizado_SemChamarABandeira()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados, cvv: "999")));

        Assert.Equal(MotivoRecusa.CartaoNaoAutorizado, decisao.Motivo);
        Assert.Empty(_banco.BandeiraExterna.Pedidos);
    }

    [Fact]
    public async Task CartaoPendente_CartaoPendenteRegistro_SemChamarABandeira()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao(ativo: false);

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)));

        Assert.Equal(MotivoRecusa.CartaoPendenteRegistro, decisao.Motivo);
        Assert.Empty(_banco.BandeiraExterna.Pedidos);
        Assert.Equal(cartao.Id, Assert.Single(_banco.Autorizacoes).CartaoId);
    }

    [Fact]
    public async Task Aprovacao_CompraComOCodigoDaBandeira_CopiaAtualizada_EEventoNaSaida()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao(limite: 1000m);

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados), 300m));

        Assert.Equal((ResultadoDecisao.Aprovada, "A1B2C3"), (decisao.Resultado, decisao.CodigoAutorizacao));
        var autorizacao = Assert.Single(_banco.Autorizacoes);
        Assert.NotNull(autorizacao.AutorizacaoBandeiraId);
        Assert.Equal(OrigemDecisao.Bandeira, autorizacao.OrigemDecisao);
        Assert.Single(_banco.Compras);
        Assert.Equal((700m, 2L), (cartao.LimiteDisponivelInformado, cartao.VersaoLimite));

        var evento = Assert.Single(_banco.Saida.Eventos);
        Assert.Equal(("cartoes.compra-registrada", 1), (evento.Tipo, evento.Versao));
        var corpo = JsonDocument.Parse(evento.Payload).RootElement;
        Assert.Equal(autorizacao.AutorizacaoBandeiraId!.Value.Valor, corpo.GetProperty("autorizacaoBandeiraId").GetGuid());
        Assert.Equal(cartao.CartaoBandeiraId!.Value.Valor, corpo.GetProperty("cartaoBandeiraId").GetGuid());
    }

    [Theory]
    [InlineData("limite-insuficiente", MotivoRecusa.LimiteInsuficiente)]
    [InlineData("inadimplencia", MotivoRecusa.FaturaVencida)]
    [InlineData("cartao-bloqueado", MotivoRecusa.CartaoBloqueado)]
    [InlineData("cartao-nao-registrado", MotivoRecusa.CartaoNaoAutorizado)]
    [InlineData("motivo-que-o-bank-nao-conhece", MotivoRecusa.RecusadaPelaBandeira)]
    public async Task Recusas_TraduzidasPeloR9(string codigo, MotivoRecusa esperado)
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao(limite: 1000m);
        _banco.BandeiraExterna.ForcarAutorizacao = _ => new CompraRecusadaNaBandeira(codigo, cartao.CartaoBandeiraId, new LimiteInformado(1000m, 400m, 7));

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)));

        Assert.Equal(esperado, decisao.Motivo);
        var autorizacao = Assert.Single(_banco.Autorizacoes);
        Assert.Equal(esperado == MotivoRecusa.RecusadaPelaBandeira ? codigo : null, autorizacao.CodigoRecusaBandeira);
        Assert.Equal((400m, 7L), (cartao.LimiteDisponivelInformado, cartao.VersaoLimite));
        Assert.Empty(_banco.Compras);
        Assert.Empty(_banco.Saida.Eventos);
    }

    [Fact]
    public async Task PedidoABandeira_ParcelaUnica_Estabelecimento_ESemCvvNemNome()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao();

        await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)));

        var pedido = Assert.IsType<PedidoAutorizacaoBandeira>(Assert.Single(_banco.BandeiraExterna.Pedidos));
        Assert.Equal((1, "Cafeteria Ltda", 300m), (pedido.Parcelas, pedido.Estabelecimento, pedido.Valor));
        Assert.DoesNotContain(dados.Numero.Valor, pedido.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(Cvv), typeof(PedidoAutorizacaoBandeira).GetProperties().Select(p => p.Name));
        Assert.DoesNotContain("Nome", typeof(PedidoAutorizacaoBandeira).GetProperties().Select(p => p.Name));
    }

    [Fact]
    public void Estabelecimento_CortadoNoTamanhoDoContrato()
    {
        Assert.Equal(new string('x', 120), PagamentosCartoes.EstabelecimentoNaBandeira(new string('x', 150)));
        Assert.Equal("Loja", PagamentosCartoes.EstabelecimentoNaBandeira("Loja"));
    }

    [Fact]
    public void ChaveNaBandeira_UuidV5Estavel_EDiferenteEntrePagadores()
    {
        var chave = Guid.NewGuid();
        var (a, b) = (UsuarioId.Novo(CartoesDeTeste.Agora), UsuarioId.Novo(CartoesDeTeste.Agora.AddSeconds(1)));

        var primeira = PagamentosCartoes.ChaveNaBandeira(a, chave);

        Assert.Equal(primeira, PagamentosCartoes.ChaveNaBandeira(a, chave));
        Assert.NotEqual(primeira, PagamentosCartoes.ChaveNaBandeira(b, chave));
        Assert.Equal(5, primeira.Version);
    }

    [Fact]
    public async Task Indisponivel_RecusaServicoPagamentoIndisponivel_SemCompraNemEvento_CopiaIntacta()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao(limite: 1000m);
        _banco.BandeiraExterna.Indisponivel = true;

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)));

        Assert.Equal((ResultadoDecisao.Recusada, MotivoRecusa.ServicoPagamentoIndisponivel), (decisao.Resultado, decisao.Motivo));
        Assert.Empty(_banco.Compras);
        Assert.Empty(_banco.Saida.Eventos);
        Assert.Equal((1000m, 1L), (cartao.LimiteDisponivelInformado, cartao.VersaoLimite));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cobrancas.autorizacoes" && m.Tags["resultado"] == "servico-pagamento-indisponivel");
    }

    [Fact]
    public async Task CartaoDivergenteNaResposta_TratadoComoIndisponivel()
    {
        var (pf, cartao, dados) = _banco.CriarPfComCartao(limite: 1000m);
        _banco.BandeiraExterna.ForcarAutorizacao = _ => new CompraAprovadaNaBandeira(
            AutorizacaoBandeiraId.De(Guid.NewGuid()), "A1B2C3", CartaoBandeiraId.De(Guid.NewGuid()), new LimiteInformado(1000m, 700m, 2));

        var decisao = await AutorizarAsync(Pedido(pf.Id, Dados(cartao, dados)));

        Assert.Equal(MotivoRecusa.ServicoPagamentoIndisponivel, decisao.Motivo);
        Assert.Empty(_banco.Compras);
        Assert.Equal(1000m, cartao.LimiteDisponivelInformado);
    }
}

/// <summary>Solicitação com o limite escolhido e registro na hora (specs/025-bandeira-externa, US3; T070).</summary>
public sealed class SolicitacaoComRegistroTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    [Theory]
    [InlineData("99.99")]
    [InlineData("5000.01")]
    [InlineData("100.001")]
    public async Task LimiteForaDaFaixa_ErroNoCampoLimite(string limite)
    {
        var pf = _banco.CriarPf();

        var resultado = await _banco.SolicitarCartao().ExecutarAsync(
            new SolicitarCartaoComando(pf.Id, "001", decimal.Parse(limite, System.Globalization.CultureInfo.InvariantCulture)), Ct);

        Assert.Equal("limite", Assert.Single(resultado.Erros).Campo);
        Assert.Empty(_banco.Cartoes);
    }

    [Fact]
    public async Task BandeiraConfirma_CartaoAtivo_ComOIdEACopia_EPedidoSemCvvNemNome()
    {
        var pf = _banco.CriarPf();

        var resultado = await _banco.SolicitarCartao().ExecutarAsync(new SolicitarCartaoComando(pf.Id, "002", 2000m), Ct);

        var cartao = resultado.Valor.Cartao;
        Assert.Equal((EstadoCartao.Ativo, 2000m, 2000m), (cartao.Estado, cartao.LimiteTotal, cartao.LimiteDisponivelInformado));
        Assert.NotNull(cartao.CartaoBandeiraId);
        var pedido = Assert.IsType<PedidoRegistroBandeira>(Assert.Single(_banco.BandeiraExterna.Pedidos));
        Assert.Equal((cartao.Id.Valor, "mastercard", 0m, 2000m), (pedido.ChaveIdempotencia, pedido.Rede, pedido.LimiteUtilizado, pedido.LimiteTotal));
        Assert.Empty(pedido.FaturasEmAtraso);
        Assert.Equal(cartao.Validade.ToString(), pedido.Validade);
        Assert.DoesNotContain(pedido.Numero.Valor, pedido.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SemLimite_UsaOPadrao()
    {
        var pf = _banco.CriarPf();
        _banco.Opcoes.LimitePadrao = 1500m;

        var resultado = await _banco.SolicitarCartao().ExecutarAsync(new SolicitarCartaoComando(pf.Id, "001"), Ct);

        Assert.Equal(1500m, resultado.Valor.Cartao.LimiteTotal);
    }

    [Fact]
    public async Task BandeiraFalha_SucessoComOCartaoPendente()
    {
        var pf = _banco.CriarPf();
        _banco.BandeiraExterna.Indisponivel = true;

        var resultado = await _banco.SolicitarCartao().ExecutarAsync(new SolicitarCartaoComando(pf.Id, "001", 2000m), Ct);

        Assert.True(resultado.Sucesso);
        Assert.Equal(EstadoCartao.PendenteRegistro, Assert.Single(_banco.Cartoes).Estado);
    }
}

/// <summary>Rotina de pendentes (specs/025-bandeira-externa, R6; T071).</summary>
public sealed class RegistrarCartoesPendentesTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task RegistraNoMaximoOLote_UmPorVez()
    {
        for (var i = 0; i < 3; i++)
        {
            _banco.CriarPfComCartao(ativo: false);
        }

        var resumo = await _banco.RegistrarCartoesPendentes().ExecutarAsync(2, Ct);

        Assert.Equal(2, resumo.Ativados);
        Assert.Equal(1, _banco.Cartoes.Count(c => c.Estado == EstadoCartao.PendenteRegistro));
    }

    [Fact]
    public async Task CartaoAntigo_LevaOConsumoEAsFaturasVencidas_EApagaORegistroInicial()
    {
        var (_, cartao, _) = _banco.CriarPfComCartao(limite: 5000m, ativo: false);
        _banco.RegistrosIniciais.Add(new RegistroInicialBandeira(cartao.Id, 300m));
        var compra = _banco.Comprar(cartao, _banco.CriarPj(), 100m);
        var vencida = _banco.Faturas[^1];
        vencida.LancarAVista(compra.Compra, _banco.Relogio.Agora);
        vencida.Liberar(new DateOnly(2026, 12, 8), _banco.Relogio.Agora);
        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

        await _banco.RegistrarCartoesPendentes().ExecutarAsync(50, Ct);

        var pedido = Assert.IsType<PedidoRegistroBandeira>(Assert.Single(_banco.BandeiraExterna.Pedidos));
        Assert.Equal(300m, pedido.LimiteUtilizado);
        Assert.Equal([vencida.Id.Valor], pedido.FaturasEmAtraso);
        Assert.Empty(_banco.RegistrosIniciais);
        Assert.NotNull(vencida.InadimplenciaAvisadaEm);
        Assert.Equal(EstadoCartao.Ativo, cartao.Estado);
    }

    [Fact]
    public async Task Indisponivel_EncerraARodadaSemExcecao()
    {
        _banco.CriarPfComCartao(ativo: false);
        _banco.CriarPfComCartao(ativo: false);
        _banco.BandeiraExterna.Indisponivel = true;

        var resumo = await _banco.RegistrarCartoesPendentes().ExecutarAsync(50, Ct);

        Assert.True(resumo.Interrompida);
        Assert.Single(_banco.BandeiraExterna.Pedidos);
    }

    [Fact]
    public async Task CartaoJaAtivo_EhIgnorado()
    {
        var (_, cartao, _) = _banco.CriarPfComCartao();

        var (_, resultado) = await _banco.RegistroNaBandeira().RegistrarAsync(cartao, Ct);

        Assert.Equal(ResultadoRegistro.JaAtivo, resultado);
        Assert.Empty(_banco.BandeiraExterna.Pedidos);
    }
}

/// <summary>Avisos pelo Worker (specs/025-bandeira-externa, R7; T052, T084).</summary>
public sealed class AvisosBandeiraTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task ConfirmarCompra_ChamaABandeira_EAtualizaACopiaSoComVersaoMaior()
    {
        await _banco.IniciarAsync(Ct);
        var (_, cartao, _) = _banco.CriarPfComCartao(limite: 1000m);
        var naBandeira = _banco.BandeiraExterna.Do(cartao.CartaoBandeiraId)!;
        naBandeira.Utilizado = 300m;
        naBandeira.Versao = 3;
        var reserva = AutorizacaoBandeiraId.De(Guid.NewGuid());

        await _banco.AvisosBandeira().ConfirmarCompraAsync(new CompraRegistrada(cartao.Id, reserva), Ct);

        Assert.Equal(reserva, Assert.Single(_banco.BandeiraExterna.Pedidos));
        Assert.Equal((700m, 3L), (cartao.LimiteDisponivelInformado, cartao.VersaoLimite));
    }

    [Fact]
    public async Task Indisponivel_LancaExcecao_ParaANovaTentativa()
    {
        var (_, cartao, _) = _banco.CriarPfComCartao();
        _banco.BandeiraExterna.Indisponivel = true;

        await Assert.ThrowsAsync<BandeiraIndisponivelException>(() =>
            _banco.AvisosBandeira().ConfirmarCompraAsync(new CompraRegistrada(cartao.Id, AutorizacaoBandeiraId.De(Guid.NewGuid())), Ct));
        await Assert.ThrowsAsync<BandeiraIndisponivelException>(() =>
            _banco.AvisosBandeira().InformarInadimplenciaAsync(new FaturaVencidaNoBank(cartao.Id, cartao.CartaoBandeiraId!.Value, FaturaId.Novo(CartoesDeTeste.Agora)), Ct));
    }

    [Fact]
    public async Task PagamentoFatura_ChaveEhAFatura_EAtualizaACopia()
    {
        await _banco.IniciarAsync(Ct);
        var (_, cartao, _) = _banco.CriarPfComCartao(limite: 1000m);
        _banco.BandeiraExterna.Do(cartao.CartaoBandeiraId)!.Utilizado = 800m;
        var fatura = FaturaId.Novo(CartoesDeTeste.Agora);

        await _banco.AvisosBandeira().InformarPagamentoFaturaAsync(new FaturaPagaNoBank(cartao.Id, cartao.CartaoBandeiraId!.Value, fatura, 800m), Ct);

        Assert.Equal((cartao.CartaoBandeiraId!.Value, fatura, 800m), Assert.IsType<(CartaoBandeiraId, FaturaId, decimal)>(Assert.Single(_banco.BandeiraExterna.Pedidos)));
        Assert.Equal(1000m, cartao.LimiteDisponivelInformado);
    }

    [Fact]
    public async Task LiberacaoAcimaDoUtilizado_LancaComLogDeErro()
    {
        var (_, cartao, _) = _banco.CriarPfComCartao(limite: 1000m);
        var logger = new LoggerCapturado<AvisosBandeira>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => _banco.AvisosBandeira(logger).InformarPagamentoFaturaAsync(
            new FaturaPagaNoBank(cartao.Id, cartao.CartaoBandeiraId!.Value, FaturaId.Novo(CartoesDeTeste.Agora), 10m), Ct));
        Assert.Contains(logger.Registros, r => r.Nivel == Microsoft.Extensions.Logging.LogLevel.Error);
    }
}

/// <summary>Pagamento de fatura e rotina diária avisando a bandeira (specs/025-bandeira-externa, US4; T082, T083).</summary>
public sealed class FaturaComBandeiraTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private Fatura FaturaLiberada(Cartao cartao, decimal valor, DateOnly liberacao)
    {
        var compra = _banco.Comprar(cartao, _banco.CriarPj(), valor);
        var fatura = _banco.Faturas[^1];
        fatura.LancarAVista(compra.Compra, _banco.Relogio.Agora);
        fatura.Liberar(liberacao, _banco.Relogio.Agora);
        return fatura;
    }

    [Fact]
    public async Task CartaoPendente_PagamentoAbateORegistroInicial_SemEvento_ENaoChamaABandeira()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao(ativo: false);
        _banco.RegistrosIniciais.Add(new RegistroInicialBandeira(cartao.Id, 1500m));
        FaturaLiberada(cartao, 1000m, new DateOnly(2026, 12, 8));
        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 9, 15, 0, 0, TimeSpan.Zero);

        var resultado = await _banco.PagarFatura().ExecutarAsync(new PagarFaturaComando(pf.Id, "2026-12", Guid.NewGuid().ToString()), Ct);

        Assert.True(resultado.Sucesso);
        Assert.Equal(500m, Assert.Single(_banco.RegistrosIniciais).LimiteUtilizado);
        Assert.Empty(_banco.Saida.Eventos);
        Assert.Empty(_banco.BandeiraExterna.Pedidos);
    }

    [Fact]
    public async Task RotinaDiaria_FaturaVencidaDeCartaoAtivo_GeraUmAvisoSo_EPendenteNaoGera()
    {
        var (_, ativo, _) = _banco.CriarPfComCartao();
        var (_, pendente, _) = _banco.CriarPfComCartao(ativo: false);
        var vencida = FaturaLiberada(ativo, 100m, new DateOnly(2026, 12, 8));
        FaturaLiberada(pendente, 100m, new DateOnly(2026, 12, 8));
        _banco.Relogio.Agora = new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);

        var primeira = await _banco.ProcessarCartoesDoDia().ExecutarAsync(Ct);
        var segunda = await _banco.ProcessarCartoesDoDia().ExecutarAsync(Ct);

        Assert.Equal((1, 0), (primeira.InadimplenciasAvisadas, segunda.InadimplenciasAvisadas));
        var evento = Assert.Single(_banco.Saida.Eventos);
        Assert.Equal("cartoes.fatura-vencida", evento.Tipo);
        Assert.Equal(vencida.Id.Valor, JsonDocument.Parse(evento.Payload).RootElement.GetProperty("faturaId").GetGuid());
        Assert.NotNull(vencida.InadimplenciaAvisadaEm);
    }
}
