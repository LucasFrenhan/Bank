using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>
/// Cartão, cópia do limite e autorização decidida pela bandeira externa (specs/014-cartao-credito-cobrancas, FR-004 a
/// FR-006; specs/025-bandeira-externa, R4, R6, R8, R9; data-model §1).
/// </summary>
public class CartaoTests
{
    private static readonly DateTimeOffset Agora = CartoesDeTeste.Agora;

    [Fact]
    public void Emitir_NascePendente_ComACopiaIgualAoTotal_EVersao0()
    {
        var cartao = CartoesDeTeste.Cartao(2000m, ativo: false);

        Assert.Equal(Bandeira.CodigoVisa, cartao.CodigoBandeira);
        Assert.Equal("LUCAS SILVA", cartao.NomeImpresso);
        Assert.Equal((EstadoCartao.PendenteRegistro, 2000m, 0L), (cartao.Estado, cartao.LimiteDisponivelInformado, cartao.VersaoLimite));
        Assert.Null(cartao.RegistradoEm);
        Assert.Null(cartao.CartaoBandeiraId);
    }

    [Fact]
    public void Ativar_GravaOIdDaBandeiraACopiaEORegistro_SoAPartirDePendente()
    {
        var cartao = CartoesDeTeste.Cartao(2000m, ativo: false);
        var id = CartaoBandeiraId.De(Guid.NewGuid());

        cartao.Ativar(id, new LimiteInformado(2000m, 1700m, 1), Agora);

        Assert.Equal((EstadoCartao.Ativo, id, Agora, 1700m, 1L), (cartao.Estado, cartao.CartaoBandeiraId!.Value, cartao.RegistradoEm!.Value, cartao.LimiteDisponivelInformado, cartao.VersaoLimite));
        Assert.Throws<InvalidOperationException>(() => cartao.Ativar(id, new LimiteInformado(2000m, 2000m, 2), Agora));
    }

    [Fact]
    public void AtualizarLimite_SoComVersaoMaior_EACopiaPodeFicarNegativa()
    {
        var cartao = CartoesDeTeste.Cartao(1000m);

        Assert.False(cartao.AtualizarLimite(new LimiteInformado(1000m, 1m, 1)));
        Assert.Equal(1000m, cartao.LimiteDisponivelInformado);

        Assert.True(cartao.AtualizarLimite(new LimiteInformado(1000m, -300m, 5)));
        Assert.False(cartao.AtualizarLimite(new LimiteInformado(1000m, 900m, 4)));
        Assert.Equal((-300m, 5L), (cartao.LimiteDisponivelInformado, cartao.VersaoLimite));
    }

    [Fact]
    public void Aprovar_ExigeOCodigoDaBandeira_EGravaOIdDaReservaEAOrigem()
    {
        var cartao = CartoesDeTeste.Cartao();
        var reserva = AutorizacaoBandeiraId.De(Guid.NewGuid());

        var autorizacao = AutorizacaoCartao.Aprovar(ReferenciaCobranca.De(Guid.NewGuid()), PlanoParcelamento.AVista(10m), cartao, Guid.NewGuid(), reserva, "a1b2c3", Agora);

        Assert.Equal(("A1B2C3", reserva, OrigemDecisao.Bandeira), (autorizacao.CodigoAutorizacao, autorizacao.AutorizacaoBandeiraId!.Value, autorizacao.OrigemDecisao));
        Assert.Throws<ArgumentException>(() =>
            AutorizacaoCartao.Aprovar(ReferenciaCobranca.De(Guid.NewGuid()), PlanoParcelamento.AVista(10m), cartao, Guid.NewGuid(), reserva, "1234567", Agora));
    }

    [Fact]
    public void CodigoRecusaBandeira_SoComRecusadaPelaBandeira()
    {
        var numero = CartoesDeTeste.Numero;
        var pagador = UsuarioId.Novo(Agora);

        var desconhecida = AutorizacaoCartao.Recusar(
            ReferenciaCobranca.De(Guid.NewGuid()), PlanoParcelamento.AVista(10m), pagador, null, numero, MotivoRecusa.RecusadaPelaBandeira, Guid.NewGuid(), Agora, "codigo-novo");

        Assert.Equal(("codigo-novo", OrigemDecisao.Bandeira), (desconhecida.CodigoRecusaBandeira, desconhecida.OrigemDecisao));
        Assert.Throws<ArgumentException>(() => AutorizacaoCartao.Recusar(
            ReferenciaCobranca.De(Guid.NewGuid()), PlanoParcelamento.AVista(10m), pagador, null, numero, MotivoRecusa.LimiteInsuficiente, Guid.NewGuid(), Agora, "x"));
        Assert.Throws<ArgumentException>(() => AutorizacaoCartao.Recusar(
            ReferenciaCobranca.De(Guid.NewGuid()), PlanoParcelamento.AVista(10m), pagador, null, numero, MotivoRecusa.RecusadaPelaBandeira, Guid.NewGuid(), Agora));
    }

    [Fact]
    public void RegistroInicial_AbateAteZero_ENuncaFicaNegativo()
    {
        var registro = new RegistroInicialBandeira(CartaoId.Novo(Agora), 300m);

        registro.Abater(100m);
        Assert.Equal(200m, registro.LimiteUtilizado);
        Assert.Throws<InvalidOperationException>(() => registro.Abater(200.01m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RegistroInicialBandeira(CartaoId.Novo(Agora), -0.01m));
    }

    [Fact]
    public void Fatura_MarcarInadimplenciaAvisada_EhIdempotente()
    {
        var fatura = CartoesDeTeste.Fatura(CartoesDeTeste.Cartao());

        fatura.MarcarInadimplenciaAvisada(Agora);
        fatura.MarcarInadimplenciaAvisada(Agora.AddDays(1));

        Assert.Equal(Agora, fatura.InadimplenciaAvisadaEm);
    }
}
