using Bandeira.Api.Application;
using Bandeira.Api.Application.Autorizacoes;
using Bandeira.Api.Application.Avisos;
using Bandeira.Api.Application.Cartoes;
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
