using Bandeira.Api.Application;
using Bandeira.Api.Application.Autorizacoes;
using Bandeira.Api.Application.Avisos;
using Bandeira.Api.Application.Cartoes;
using Bandeira.Api.Application.Estornos;
using Bandeira.Api.Domain;

namespace Bandeira.Tests.Aplicacao;

/// <summary>Registro e consulta (T011).</summary>
public class RegistrarCartaoTests
{
    private static PedidoRegistro Pedido(string numero = "4000123412341234", decimal limite = 2000.00m) =>
        new(numero, "visa", "11/31", limite, 0.00m, "BRL", []);

    [Fact]
    public async Task RegistroNovo_GravaComVersao1()
    {
        var banco = new BancoEmMemoria();

        var resultado = await banco.RegistrarCartao().ExecutarAsync("bank", Guid.NewGuid(), Pedido(), CancellationToken.None);

        Assert.True(resultado.Valor!.Criado);
        Assert.Single(banco.Cartoes);
        Assert.Equal(1, resultado.Valor.Cartao.VersaoLimite);
        Assert.Equal("1234", resultado.Valor.Cartao.UltimosDigitos);
    }

    [Fact]
    public async Task Repeticao_ComOMesmoHash_DevolveORegistroOriginal()
    {
        var banco = new BancoEmMemoria();
        var chave = Guid.NewGuid();
        var primeiro = await banco.RegistrarCartao().ExecutarAsync("bank", chave, Pedido(), CancellationToken.None);

        var repetido = await banco.RegistrarCartao().ExecutarAsync("bank", chave, Pedido(), CancellationToken.None);

        Assert.False(repetido.Valor!.Criado);
        Assert.Equal(primeiro.Valor!.Cartao.Id, repetido.Valor.Cartao.Id);
        Assert.Single(banco.Cartoes);
    }

    [Fact]
    public async Task HashDivergente_IdempotenciaDivergente()
    {
        var banco = new BancoEmMemoria();
        var chave = Guid.NewGuid();
        await banco.RegistrarCartao().ExecutarAsync("bank", chave, Pedido(), CancellationToken.None);

        var divergente = await banco.RegistrarCartao().ExecutarAsync("bank", chave, Pedido(limite: 3000.00m), CancellationToken.None);

        Assert.Same(ErrosBandeira.IdempotenciaDivergente, divergente.Erro);
    }

    [Fact]
    public async Task NumeroDeOutroRegistro_NumeroJaRegistrado()
    {
        var banco = new BancoEmMemoria();
        await banco.RegistrarCartao().ExecutarAsync("bank", Guid.NewGuid(), Pedido(), CancellationToken.None);

        var outro = await banco.RegistrarCartao().ExecutarAsync("bank", Guid.NewGuid(), Pedido(), CancellationToken.None);

        Assert.Same(ErrosBandeira.NumeroJaRegistrado, outro.Erro);
    }

    [Fact]
    public async Task RedeQueNaoBateComOPrimeiroDigito_Validacao()
    {
        var banco = new BancoEmMemoria();

        var resultado = await banco.RegistrarCartao().ExecutarAsync("bank", Guid.NewGuid(), Pedido("5000123412341234"), CancellationToken.None);

        Assert.Contains("rede", resultado.Erro!.Campos!.Keys);
        Assert.Empty(banco.Cartoes);
    }

    [Fact]
    public async Task Consulta_DeCartaoDeOutroEmissor_NaoEncontrado()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao(emissor: "outro");

        var resultado = await banco.ConsultarCartao().ExecutarAsync("bank", cartao.Id, CancellationToken.None);

        Assert.Same(ErrosBandeira.CartaoNaoEncontrado, resultado.Erro);
    }
}

/// <summary>Autorização e confirmação (T043).</summary>
public class AutorizarCompraTests
{
    private static PedidoAutorizacao Pedido(decimal valor, string numero = "4000123412341234", string validade = "11/31") =>
        new(numero, validade, valor, "BRL", "Loja", 1);

    [Fact]
    public async Task OCartao_EhBloqueadoAntesDaDecisao()
    {
        var banco = new BancoEmMemoria();
        banco.Cartao();

        await banco.AutorizarCompra().ExecutarAsync("bank", Guid.NewGuid(), Pedido(100.00m), CancellationToken.None);

        Assert.Equal(["inicio-transacao", "bloquear-cartao", "ler-chave", "adicionar-autorizacao", "commit"], banco.Chamadas);
    }

    [Fact]
    public async Task MesmaChaveEMesmoHash_DevolveADecisaoGravada_SemNovaReserva()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao();
        var chave = Guid.NewGuid();
        var primeira = await banco.AutorizarCompra().ExecutarAsync("bank", chave, Pedido(100.00m), CancellationToken.None);

        var repetida = await banco.AutorizarCompra().ExecutarAsync("bank", chave, Pedido(100.00m), CancellationToken.None);

        Assert.Equal(primeira.Valor!.Autorizacao.Id, repetida.Valor!.Autorizacao.Id);
        Assert.Single(banco.Autorizacoes);
        Assert.Equal(100.00m, cartao.LimiteUtilizado);
    }

    [Fact]
    public async Task HashDivergente_Erro()
    {
        var banco = new BancoEmMemoria();
        banco.Cartao();
        var chave = Guid.NewGuid();
        await banco.AutorizarCompra().ExecutarAsync("bank", chave, Pedido(100.00m), CancellationToken.None);

        var divergente = await banco.AutorizarCompra().ExecutarAsync("bank", chave, Pedido(200.00m), CancellationToken.None);

        Assert.Same(ErrosBandeira.IdempotenciaDivergente, divergente.Erro);
    }

    [Fact]
    public async Task NumeroNaoRegistrado_RecusaSemCartao()
    {
        var banco = new BancoEmMemoria();

        var resultado = await banco.AutorizarCompra().ExecutarAsync("bank", Guid.NewGuid(), Pedido(100.00m), CancellationToken.None);

        Assert.Equal(MotivoRecusaBandeira.CartaoNaoRegistrado, resultado.Valor!.Autorizacao.Motivo);
        Assert.Null(resultado.Valor.Autorizacao.CartaoId);
        Assert.Null(resultado.Valor.Cartao);
    }

    [Fact]
    public async Task ValidadeDiferente_RecusaCartaoNaoRegistrado_SemMexerNoLimite()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao();

        var resultado = await banco.AutorizarCompra().ExecutarAsync("bank", Guid.NewGuid(), Pedido(100.00m, validade: "12/31"), CancellationToken.None);

        Assert.Equal(MotivoRecusaBandeira.CartaoNaoRegistrado, resultado.Valor!.Autorizacao.Motivo);
        Assert.Equal(0.00m, cartao.LimiteUtilizado);
    }

    [Fact]
    public async Task Confirmacao_DeIdDesconhecido_NaoEncontrada()
    {
        var banco = new BancoEmMemoria();

        var resultado = await banco.ConfirmarAutorizacao().ExecutarAsync("bank", AutorizacaoBandeiraId.Novo(DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Same(ErrosBandeira.AutorizacaoNaoEncontrada, resultado.Erro);
    }

    [Fact]
    public async Task Confirmacao_DeRecusada_AutorizacaoRecusada()
    {
        var banco = new BancoEmMemoria();
        banco.Cartao(total: 100.00m);
        var recusada = await banco.AutorizarCompra().ExecutarAsync("bank", Guid.NewGuid(), Pedido(500.00m), CancellationToken.None);

        var resultado = await banco.ConfirmarAutorizacao().ExecutarAsync("bank", recusada.Valor!.Autorizacao.Id, CancellationToken.None);

        Assert.Same(ErrosBandeira.AutorizacaoRecusada, resultado.Erro);
    }

    [Fact]
    public async Task Confirmacao_BloqueiaOCartaoAntesDeAlterar()
    {
        var banco = new BancoEmMemoria();
        banco.Cartao();
        var aprovada = await banco.AutorizarCompra().ExecutarAsync("bank", Guid.NewGuid(), Pedido(100.00m), CancellationToken.None);
        banco.Chamadas.Clear();

        var resultado = await banco.ConfirmarAutorizacao().ExecutarAsync("bank", aprovada.Valor!.Autorizacao.Id, CancellationToken.None);

        Assert.False(resultado.Valor!.Tardia);
        Assert.Equal(["inicio-transacao", "bloquear-cartao", "ler-autorizacao-para-alterar", "commit"], banco.Chamadas);
    }
}

/// <summary>Expiração das reservas (T063).</summary>
public class ExpirarReservasTests
{
    [Fact]
    public async Task SoAsVencidas_EmLotes_CadaUmaComOCartaoBloqueado()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao(total: 1000.00m);
        var autorizar = banco.AutorizarCompra();
        for (var i = 0; i < 3; i++)
        {
            await autorizar.ExecutarAsync("bank", Guid.NewGuid(), new PedidoAutorizacao("4000123412341234", "11/31", 100.00m, "BRL", "Loja", 1), CancellationToken.None);
        }

        banco.Relogio.Avancar(TimeSpan.FromMinutes(13));
        await autorizar.ExecutarAsync("bank", Guid.NewGuid(), new PedidoAutorizacao("4000123412341234", "11/31", 50.00m, "BRL", "Loja", 1), CancellationToken.None);
        banco.Relogio.Avancar(TimeSpan.FromMinutes(2));
        banco.Chamadas.Clear();

        Assert.Equal(2, await banco.ExpirarReservas().ExecutarAsync(lote: 2, CancellationToken.None));
        Assert.Equal(2, banco.Chamadas.Count(c => c == "bloquear-cartao"));
        Assert.Equal(1, await banco.ExpirarReservas().ExecutarAsync(lote: 2, CancellationToken.None));
        Assert.Equal(0, await banco.ExpirarReservas().ExecutarAsync(lote: 2, CancellationToken.None));
        Assert.Equal(50.00m, cartao.LimiteUtilizado);
    }

    [Fact]
    public async Task ConfirmadaOuJaDesfeita_NaoMuda()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao(total: 1000.00m);
        var aprovada = await banco.AutorizarCompra().ExecutarAsync("bank", Guid.NewGuid(), new PedidoAutorizacao("4000123412341234", "11/31", 100.00m, "BRL", "Loja", 1), CancellationToken.None);
        await banco.ConfirmarAutorizacao().ExecutarAsync("bank", aprovada.Valor!.Autorizacao.Id, CancellationToken.None);
        banco.Relogio.Avancar(TimeSpan.FromMinutes(20));

        Assert.Equal(0, await banco.ExpirarReservas().ExecutarAsync(lote: 10, CancellationToken.None));
        Assert.Equal(100.00m, cartao.LimiteUtilizado);
    }
}

/// <summary>Avisos de pagamento de fatura e inadimplência (T081).</summary>
public class RegistrarAvisosTests
{
    [Fact]
    public async Task PagamentoFatura_BloqueiaOCartao_EOLiberaUmaVez()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao(total: 1000.00m, utilizado: 800.00m);
        var pedido = new PedidoPagamentoFatura(Guid.NewGuid(), 800.00m, "BRL");

        var primeiro = await banco.RegistrarPagamentoFatura().ExecutarAsync("bank", cartao.Id, pedido, CancellationToken.None);
        var repetido = await banco.RegistrarPagamentoFatura().ExecutarAsync("bank", cartao.Id, pedido, CancellationToken.None);

        Assert.False(primeiro.Valor!.Repetido);
        Assert.True(repetido.Valor!.Repetido);
        Assert.Equal(0.00m, cartao.LimiteUtilizado);
        Assert.Equal("bloquear-cartao", banco.Chamadas[1]);
        Assert.Single(banco.Pagamentos);
    }

    [Fact]
    public async Task PagamentoFatura_AcimaDoUtilizado_ErroSemGravar()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao(total: 1000.00m, utilizado: 100.00m);

        var resultado = await banco.RegistrarPagamentoFatura().ExecutarAsync("bank", cartao.Id, new PedidoPagamentoFatura(Guid.NewGuid(), 100.01m, "BRL"), CancellationToken.None);

        Assert.Same(ErrosBandeira.LiberacaoAcimaDoUtilizado, resultado.Erro);
        Assert.Empty(banco.Pagamentos);
        Assert.Equal(100.00m, cartao.LimiteUtilizado);
    }

    [Fact]
    public async Task Inadimplencia_RepetidaSemNovoEfeito()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao();
        var fatura = Guid.NewGuid();

        var marcada = await banco.RegistrarInadimplencia().ExecutarAsync("bank", cartao.Id, fatura, CancellationToken.None);
        var repetida = await banco.RegistrarInadimplencia().ExecutarAsync("bank", cartao.Id, fatura, CancellationToken.None);

        Assert.Equal(EfeitoInadimplencia.Marcada, marcada.Valor!.Efeito);
        Assert.Equal(EfeitoInadimplencia.Repetida, repetida.Valor!.Efeito);
        Assert.Single(cartao.FaturasEmAtraso);
        Assert.Equal("bloquear-cartao", banco.Chamadas[1]);
    }

    [Fact]
    public async Task Inadimplencia_DeFaturaJaPaga_EhIgnorada()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao(utilizado: 300.00m);
        var fatura = Guid.NewGuid();
        await banco.RegistrarPagamentoFatura().ExecutarAsync("bank", cartao.Id, new PedidoPagamentoFatura(fatura, 300.00m, "BRL"), CancellationToken.None);

        var resultado = await banco.RegistrarInadimplencia().ExecutarAsync("bank", cartao.Id, fatura, CancellationToken.None);

        Assert.Equal(EfeitoInadimplencia.IgnoradaFaturaPaga, resultado.Valor!.Efeito);
        Assert.False(cartao.Inadimplente);
    }

    [Fact]
    public async Task CartaoDeOutroEmissor_NaoEncontrado()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao(emissor: "outro");

        var resultado = await banco.RegistrarInadimplencia().ExecutarAsync("bank", cartao.Id, Guid.NewGuid(), CancellationToken.None);

        Assert.Same(ErrosBandeira.CartaoNaoEncontrado, resultado.Erro);
    }
}

/// <summary>Estornos, avisos e liberação de limite (specs/027-pagamento-parcial-estorno; T038, T084).</summary>
public class EstornosCasosDeUsoTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Solicitar_CriaPendente_ComOCartaoBloqueadoAntes_EMesmaChaveDevolveOMesmo()
    {
        var banco = new BancoEmMemoria();
        var autorizacao = banco.Compra(banco.Cartao());
        var chave = Guid.NewGuid();

        var primeiro = await banco.SolicitarEstorno().ExecutarAsync("bank", autorizacao.Id, chave, Ct);
        var repetido = await banco.SolicitarEstorno().ExecutarAsync("bank", autorizacao.Id, chave, Ct);
        var outraChave = await banco.SolicitarEstorno().ExecutarAsync("bank", autorizacao.Id, Guid.NewGuid(), Ct);

        Assert.Equal(SituacaoEstornoBandeira.Pendente, primeiro.Valor!.Situacao);
        Assert.Same(primeiro.Valor, repetido.Valor);
        Assert.Same(primeiro.Valor, outraChave.Valor); // o pendente da autorização é devolvido
        Assert.Single(banco.Estornos);
        Assert.True(banco.Chamadas.IndexOf("bloquear-cartao") < banco.Chamadas.IndexOf("adicionar-estorno"));
    }

    [Fact]
    public async Task Solicitar_DepoisDeRecusado_CriaOutro()
    {
        var banco = new BancoEmMemoria();
        var autorizacao = banco.Compra(banco.Cartao());
        var primeiro = (await banco.SolicitarEstorno().ExecutarAsync("bank", autorizacao.Id, Guid.NewGuid(), Ct)).Valor!;
        await banco.DecidirEstorno().RecusarAsync(primeiro.Id, new PedidoRecusaEstorno("Prazo da loja"), Ct);

        var segundo = await banco.SolicitarEstorno().ExecutarAsync("bank", autorizacao.Id, Guid.NewGuid(), Ct);

        Assert.NotEqual(primeiro.Id, segundo.Valor!.Id);
        Assert.Equal(2, banco.Estornos.Count);
    }

    [Fact]
    public async Task Solicitar_AutorizacaoNaoConfirmadaOuDeOutroEmissor()
    {
        var banco = new BancoEmMemoria();
        var reservada = banco.Compra(banco.Cartao(), confirmar: false);
        var deOutro = banco.Compra(banco.Cartao("4000123412349999", emissor: "outro"));

        Assert.Same(ErrosBandeira.AutorizacaoNaoConfirmada, (await banco.SolicitarEstorno().ExecutarAsync("bank", reservada.Id, Guid.NewGuid(), Ct)).Erro);
        Assert.Same(ErrosBandeira.AutorizacaoNaoEncontrada, (await banco.SolicitarEstorno().ExecutarAsync("bank", deOutro.Id, Guid.NewGuid(), Ct)).Erro);
        Assert.Empty(banco.Estornos);
    }

    [Fact]
    public async Task Decidir_GeraOAvisoNaMesmaTransacao_EDecisaoImutavel()
    {
        var banco = new BancoEmMemoria();
        var autorizacao = banco.Compra(banco.Cartao());
        var estorno = (await banco.SolicitarEstorno().ExecutarAsync("bank", autorizacao.Id, Guid.NewGuid(), Ct)).Valor!;
        banco.Chamadas.Clear();

        var aprovado = await banco.DecidirEstorno().AprovarAsync(estorno.Id, Ct);
        var repetido = await banco.DecidirEstorno().AprovarAsync(estorno.Id, Ct);
        var recusa = await banco.DecidirEstorno().RecusarAsync(estorno.Id, new PedidoRecusaEstorno("Tarde"), Ct);

        Assert.Equal(SituacaoEstornoBandeira.Aprovado, aprovado.Valor!.Situacao);
        Assert.True(repetido.Sucesso);
        Assert.Same(ErrosBandeira.EstornoJaDecidido, recusa.Erro);
        Assert.Single(banco.AvisosEstorno);
        Assert.Equal(["inicio-transacao", "bloquear-cartao", "ler-estorno-para-alterar", "adicionar-aviso-estorno", "commit"], banco.Chamadas.Take(5));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Recusar_SemMotivo_Validacao(string? motivo)
    {
        var banco = new BancoEmMemoria();
        var estorno = (await banco.SolicitarEstorno().ExecutarAsync("bank", banco.Compra(banco.Cartao()).Id, Guid.NewGuid(), Ct)).Valor!;

        var resultado = await banco.DecidirEstorno().RecusarAsync(estorno.Id, new PedidoRecusaEstorno(motivo), Ct);

        Assert.Contains("motivo", resultado.Erro!.Campos!.Keys);
        Assert.Equal(SituacaoEstornoBandeira.Pendente, estorno.Situacao);
    }

    [Fact]
    public async Task Decidir_Inexistente_NaoEncontrado()
    {
        var banco = new BancoEmMemoria();

        Assert.Same(ErrosBandeira.EstornoNaoEncontrado, (await banco.DecidirEstorno().AprovarAsync(EstornoBandeiraId.Novo(DateTimeOffset.UtcNow), Ct)).Erro);
    }

    [Fact]
    public async Task AprovacaoAutomatica_SoOsPendentesMaisAntigosQueOPrazo()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao();
        var antigo = (await banco.SolicitarEstorno().ExecutarAsync("bank", banco.Compra(cartao).Id, Guid.NewGuid(), Ct)).Valor!;
        banco.Relogio.Avancar(TimeSpan.FromHours(23));
        var novo = (await banco.SolicitarEstorno().ExecutarAsync("bank", banco.Compra(cartao).Id, Guid.NewGuid(), Ct)).Valor!;
        banco.Relogio.Avancar(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));

        var aprovados = await banco.DecidirEstorno().AprovarPendentesAsync(TimeSpan.FromHours(24), 100, Ct);

        Assert.Equal(1, aprovados);
        Assert.Equal((SituacaoEstornoBandeira.Aprovado, SituacaoEstornoBandeira.Pendente), (antigo.Situacao, novo.Situacao));
    }

    [Fact]
    public async Task IniciarPeloOperador_CriaAprovadoComAviso_OuConcluiOPendenteDoEmissor()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao();
        var semPedido = banco.Compra(cartao);
        var comPedido = banco.Compra(cartao);
        var pendente = (await banco.SolicitarEstorno().ExecutarAsync("bank", comPedido.Id, Guid.NewGuid(), Ct)).Valor!;

        var criado = await banco.IniciarEstornoOperador().ExecutarAsync(semPedido.Id, Ct);
        var concluido = await banco.IniciarEstornoOperador().ExecutarAsync(comPedido.Id, Ct);
        var repetido = await banco.IniciarEstornoOperador().ExecutarAsync(comPedido.Id, Ct);

        Assert.Equal((OrigemEstornoBandeira.Operador, SituacaoEstornoBandeira.Aprovado), (criado.Valor!.Origem, criado.Valor.Situacao));
        Assert.Same(pendente, concluido.Valor);
        Assert.Equal((OrigemEstornoBandeira.Emissor, SituacaoEstornoBandeira.Aprovado), (pendente.Origem, pendente.Situacao));
        Assert.Same(pendente, repetido.Valor);
        Assert.Equal(2, banco.AvisosEstorno.Count);
        Assert.Same(ErrosBandeira.AutorizacaoNaoEncontrada, (await banco.IniciarEstornoOperador().ExecutarAsync(AutorizacaoBandeiraId.Novo(DateTimeOffset.UtcNow), Ct)).Erro);
    }

    [Fact]
    public async Task Avisos_DoEmissor_EmOrdem_SemOsRecebidos()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao();
        var primeiro = (await banco.SolicitarEstorno().ExecutarAsync("bank", banco.Compra(cartao).Id, Guid.NewGuid(), Ct)).Valor!;
        var segundo = (await banco.SolicitarEstorno().ExecutarAsync("bank", banco.Compra(cartao).Id, Guid.NewGuid(), Ct)).Valor!;
        await banco.DecidirEstorno().RecusarAsync(primeiro.Id, new PedidoRecusaEstorno("Prazo da loja"), Ct);
        banco.Relogio.Avancar(TimeSpan.FromSeconds(1));
        await banco.DecidirEstorno().AprovarAsync(segundo.Id, Ct);
        await banco.IniciarEstornoOperador().ExecutarAsync(banco.Compra(banco.Cartao("4000123412349999", emissor: "outro")).Id, Ct);

        var avisos = (await banco.ListarAvisosEstorno().ExecutarAsync("bank", null, Ct)).Valor!.Avisos;
        Assert.Equal([primeiro.Id, segundo.Id], avisos.Select(a => a.Estorno.Id));

        Assert.True((await banco.ConfirmarRecebimentoAviso().ExecutarAsync("bank", avisos[0].Aviso.Id, Ct)).Sucesso);
        Assert.True((await banco.ConfirmarRecebimentoAviso().ExecutarAsync("bank", avisos[0].Aviso.Id, Ct)).Sucesso); // repetição
        Assert.Equal([segundo.Id], (await banco.ListarAvisosEstorno().ExecutarAsync("bank", 50, Ct)).Valor!.Avisos.Select(a => a.Estorno.Id));
        Assert.Same(ErrosBandeira.AvisoNaoEncontrado, (await banco.ConfirmarRecebimentoAviso().ExecutarAsync("outro", avisos[1].Aviso.Id, Ct)).Erro);
        Assert.Contains("limite", (await banco.ListarAvisosEstorno().ExecutarAsync("bank", 0, Ct)).Erro!.Campos!.Keys);
    }

    [Fact]
    public async Task Liberar_IdempotentePorLiberacaoId_ComOCartaoBloqueado()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao(total: 1000m, utilizado: 500m);
        var pedido = new PedidoLiberacao(Guid.NewGuid(), 200m, "BRL");

        var primeira = await banco.LiberarLimite().ExecutarAsync("bank", cartao.Id, pedido, Ct);
        var repetida = await banco.LiberarLimite().ExecutarAsync("bank", cartao.Id, pedido, Ct);

        Assert.Equal((false, true), (primeira.Valor!.Repetida, repetida.Valor!.Repetida));
        Assert.Equal(300m, cartao.LimiteUtilizado);
        Assert.Single(banco.Liberacoes);
        Assert.Equal("bloquear-cartao", banco.Chamadas[1]);
    }

    [Fact]
    public async Task Liberar_AcimaDoUtilizado_ErroSemGravar_EValidacao()
    {
        var banco = new BancoEmMemoria();
        var cartao = banco.Cartao(total: 1000m, utilizado: 100m);

        var acima = await banco.LiberarLimite().ExecutarAsync("bank", cartao.Id, new PedidoLiberacao(Guid.NewGuid(), 100.01m, "BRL"), Ct);
        var invalido = await banco.LiberarLimite().ExecutarAsync("bank", cartao.Id, new PedidoLiberacao(null, 0m, "USD"), Ct);
        var deOutro = await banco.LiberarLimite().ExecutarAsync("outro", cartao.Id, new PedidoLiberacao(Guid.NewGuid(), 10m, "BRL"), Ct);

        Assert.Same(ErrosBandeira.LiberacaoAcimaDoUtilizado, acima.Erro);
        Assert.Equal(["liberacaoId", "valor", "moeda"], invalido.Erro!.Campos!.Keys);
        Assert.Same(ErrosBandeira.CartaoNaoEncontrado, deOutro.Erro);
        Assert.Empty(banco.Liberacoes);
        Assert.Equal(100m, cartao.LimiteUtilizado);
    }
}
