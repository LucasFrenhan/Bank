using Bandeira.Api.Domain;

namespace Bandeira.Tests.Dominio;

/// <summary>Decisão, reserva e confirmação (T040; FR-004 a FR-007).</summary>
public class DecisaoAutorizacaoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);

    private static AutorizacaoBandeira Aprovar(CartaoBandeira cartao, decimal valor) => AutorizacaoBandeira.Aprovar(
        AutorizacaoBandeiraId.Novo(Agora), cartao, "bank", Guid.NewGuid(), "hash", valor, "Loja", 1, Agora);

    [Fact]
    public void Ordem_BloqueadoAntesDeInadimplenciaAntesDeLimite()
    {
        var cartao = CartaoBandeiraTests.Novo(100.00m, 0.00m, FaturaEmissorId.De(Guid.NewGuid()));
        cartao.Bloquear();

        Assert.Equal(MotivoRecusaBandeira.CartaoBloqueado, cartao.Decidir(500.00m));
    }

    [Fact]
    public void Ordem_InadimplenciaAntesDeLimite()
    {
        var cartao = CartaoBandeiraTests.Novo(100.00m, 0.00m, FaturaEmissorId.De(Guid.NewGuid()));

        Assert.Equal(MotivoRecusaBandeira.Inadimplencia, cartao.Decidir(500.00m));
    }

    [Fact]
    public void ValorIgualAoDisponivel_Aprova_EAcima_Recusa()
    {
        var cartao = CartaoBandeiraTests.Novo(1000.00m, 700.00m);

        Assert.Null(cartao.Decidir(300.00m));
        Assert.Equal(MotivoRecusaBandeira.LimiteInsuficiente, cartao.Decidir(300.01m));
    }

    [Fact]
    public void Aprovacao_Reserva_ComPrazoDe14Minutos()
    {
        var cartao = CartaoBandeiraTests.Novo(1000.00m);

        var autorizacao = Aprovar(cartao, 300.00m);

        Assert.Equal(ResultadoAutorizacao.Aprovada, autorizacao.Resultado);
        Assert.Equal(EstadoReserva.Reservada, autorizacao.Estado);
        Assert.Equal(Agora.AddMinutes(14), autorizacao.ReservadaAte);
        Assert.Matches("^[A-Z0-9]{6}$", autorizacao.CodigoAutorizacao);
        Assert.Equal(300.00m, cartao.LimiteUtilizado);
        Assert.Equal(2, cartao.VersaoLimite);
    }

    [Fact]
    public void Recusa_NaoMudaOLimite()
    {
        var cartao = CartaoBandeiraTests.Novo(1000.00m);

        var autorizacao = AutorizacaoBandeira.Recusar(
            AutorizacaoBandeiraId.Novo(Agora), cartao.Id, "bank", Guid.NewGuid(), "hash", 2000.00m, "Loja", 1,
            MotivoRecusaBandeira.LimiteInsuficiente, Agora);

        Assert.Equal(ResultadoAutorizacao.Recusada, autorizacao.Resultado);
        Assert.Null(autorizacao.Estado);
        Assert.Null(autorizacao.CodigoAutorizacao);
        Assert.Equal(0.00m, cartao.LimiteUtilizado);
        Assert.Equal(1, cartao.VersaoLimite);
    }

    [Fact]
    public void Confirmacao_DeReservadaParaConfirmada_ERepetirNaoTemEfeito()
    {
        var cartao = CartaoBandeiraTests.Novo(1000.00m);
        var autorizacao = Aprovar(cartao, 300.00m);

        Assert.Equal(EfeitoConfirmacao.Confirmada, autorizacao.Confirmar(cartao, Agora));
        Assert.Equal(EfeitoConfirmacao.JaConfirmada, autorizacao.Confirmar(cartao, Agora));
        Assert.Equal(EstadoReserva.Confirmada, autorizacao.Estado);
        Assert.Equal(300.00m, cartao.LimiteUtilizado);
    }

    [Fact]
    public void Confirmar_Recusada_EhErro()
    {
        var cartao = CartaoBandeiraTests.Novo(1000.00m);
        var recusada = AutorizacaoBandeira.Recusar(
            AutorizacaoBandeiraId.Novo(Agora), cartao.Id, "bank", Guid.NewGuid(), "hash", 2000.00m, "Loja", 1,
            MotivoRecusaBandeira.LimiteInsuficiente, Agora);

        Assert.Throws<InvalidOperationException>(() => recusada.Confirmar(cartao, Agora));
    }

    [Fact]
    public void Desfazer_DevolveOLimite_EAConfirmacaoTardiaConsomeDeNovo()
    {
        var cartao = CartaoBandeiraTests.Novo(1000.00m);
        var autorizacao = Aprovar(cartao, 300.00m);

        Assert.True(autorizacao.Desfazer(cartao));
        Assert.False(autorizacao.Desfazer(cartao));
        Assert.Equal(0.00m, cartao.LimiteUtilizado);

        cartao.Reservar(1000.00m);
        Assert.Equal(EfeitoConfirmacao.Tardia, autorizacao.Confirmar(cartao, Agora));
        Assert.Equal(-300.00m, cartao.LimiteDisponivel);
    }

    [Fact]
    public void Confirmada_NaoEhDesfeita()
    {
        var cartao = CartaoBandeiraTests.Novo(1000.00m);
        var autorizacao = Aprovar(cartao, 300.00m);
        autorizacao.Confirmar(cartao, Agora);

        Assert.False(autorizacao.Desfazer(cartao));
        Assert.Equal(300.00m, cartao.LimiteUtilizado);
    }
}
