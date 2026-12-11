using Bandeira.Api.Domain;

namespace Bandeira.Tests.Dominio;

/// <summary>Estorno na bandeira (specs/027-pagamento-parcial-estorno, FR-012a; research R7; data-model §4; T034).</summary>
public class EstornoBandeiraTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 11, 13, 0, 0, TimeSpan.Zero);

    private static (CartaoBandeira Cartao, AutorizacaoBandeira Autorizacao) Compra(bool confirmar = true)
    {
        var cartao = CartaoBandeira.Registrar(
            CartaoBandeiraId.Novo(Agora), "bank", Guid.NewGuid(), "hash", "impressao", "1234", Rede.Visa, "11/31", 1000m, 0m, [], Agora);
        var autorizacao = AutorizacaoBandeira.Aprovar(AutorizacaoBandeiraId.Novo(Agora), cartao, "bank", Guid.NewGuid(), "hash", 300m, "Loja", 3, Agora);
        if (confirmar)
        {
            autorizacao.Confirmar(cartao, Agora);
        }

        return (cartao, autorizacao);
    }

    [Fact]
    public void PeloEmissor_Pendente_ComOValorEOCartaoDaAutorizacao()
    {
        var (cartao, autorizacao) = Compra();
        var chave = Guid.NewGuid();

        var estorno = EstornoBandeira.PeloEmissor(EstornoBandeiraId.Novo(Agora), autorizacao, chave, Agora);

        Assert.Equal(
            (SituacaoEstornoBandeira.Pendente, OrigemEstornoBandeira.Emissor, 300m, cartao.Id, (Guid?)chave, (DateTimeOffset?)null, true),
            (estorno.Situacao, estorno.Origem, estorno.Valor, estorno.CartaoId, estorno.ChaveIdempotencia, estorno.DecididoEm, estorno.Ativo));
    }

    [Fact]
    public void PendenteParaAprovado_RepetirAprovacaoEhAceito_RecusarDepoisNao()
    {
        var (_, autorizacao) = Compra();
        var estorno = EstornoBandeira.PeloEmissor(EstornoBandeiraId.Novo(Agora), autorizacao, Guid.NewGuid(), Agora);

        Assert.Equal(EfeitoDecisaoEstorno.Decidido, estorno.Aprovar(Agora.AddHours(1)));
        Assert.Equal(EfeitoDecisaoEstorno.Repetido, estorno.Aprovar(Agora.AddHours(2)));
        Assert.Equal(EfeitoDecisaoEstorno.JaDecidido, estorno.Recusar("Tarde demais", Agora.AddHours(3)));
        Assert.Equal((SituacaoEstornoBandeira.Aprovado, (DateTimeOffset?)Agora.AddHours(1), (string?)null, true),
            (estorno.Situacao, estorno.DecididoEm, estorno.Motivo, estorno.Ativo));
    }

    [Fact]
    public void PendenteParaRecusado_ComMotivo_ImutavelDepois()
    {
        var (_, autorizacao) = Compra();
        var estorno = EstornoBandeira.PeloEmissor(EstornoBandeiraId.Novo(Agora), autorizacao, Guid.NewGuid(), Agora);

        Assert.Equal(EfeitoDecisaoEstorno.Decidido, estorno.Recusar("Prazo da loja", Agora));
        Assert.Equal(EfeitoDecisaoEstorno.Repetido, estorno.Recusar("Outro motivo", Agora));
        Assert.Equal(EfeitoDecisaoEstorno.JaDecidido, estorno.Aprovar(Agora));
        Assert.Equal((SituacaoEstornoBandeira.Recusado, "Prazo da loja", false), (estorno.Situacao, estorno.Motivo, estorno.Ativo));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Recusar_SemMotivo_Recusado(string motivo)
    {
        var (_, autorizacao) = Compra();
        var estorno = EstornoBandeira.PeloEmissor(EstornoBandeiraId.Novo(Agora), autorizacao, Guid.NewGuid(), Agora);

        Assert.ThrowsAny<ArgumentException>(() => estorno.Recusar(motivo, Agora));
        Assert.Equal(SituacaoEstornoBandeira.Pendente, estorno.Situacao);
    }

    [Fact]
    public void Recusar_MotivoDe200Aceito_De201Nao()
    {
        var (_, autorizacao) = Compra();
        var estorno = EstornoBandeira.PeloEmissor(EstornoBandeiraId.Novo(Agora), autorizacao, Guid.NewGuid(), Agora);

        Assert.Throws<ArgumentOutOfRangeException>(() => estorno.Recusar(new string('x', 201), Agora));
        Assert.Equal(EfeitoDecisaoEstorno.Decidido, estorno.Recusar(new string('x', 200), Agora));
    }

    [Fact]
    public void PeloOperador_JaNasceAprovado_SemChave()
    {
        var (_, autorizacao) = Compra();

        var estorno = EstornoBandeira.PeloOperador(EstornoBandeiraId.Novo(Agora), autorizacao, Agora);

        Assert.Equal((SituacaoEstornoBandeira.Aprovado, OrigemEstornoBandeira.Operador, (Guid?)null, (DateTimeOffset?)Agora),
            (estorno.Situacao, estorno.Origem, estorno.ChaveIdempotencia, estorno.DecididoEm));
    }

    [Fact]
    public void AutorizacaoNaoConfirmada_NaoEhEstornavel()
    {
        var (_, reservada) = Compra(confirmar: false);

        Assert.False(EstornoBandeira.Estornavel(reservada));
        Assert.Throws<InvalidOperationException>(() => EstornoBandeira.PeloEmissor(EstornoBandeiraId.Novo(Agora), reservada, Guid.NewGuid(), Agora));
        Assert.Throws<InvalidOperationException>(() => EstornoBandeira.PeloOperador(EstornoBandeiraId.Novo(Agora), reservada, Agora));
    }

    [Fact]
    public void Aviso_SoDeEstornoDecidido_ConfirmadoUmaVez()
    {
        var (_, autorizacao) = Compra();
        var estorno = EstornoBandeira.PeloEmissor(EstornoBandeiraId.Novo(Agora), autorizacao, Guid.NewGuid(), Agora);
        Assert.Throws<InvalidOperationException>(() => AvisoEstorno.Para(estorno, Agora));
        estorno.Aprovar(Agora);

        var aviso = AvisoEstorno.Para(estorno, Agora);

        Assert.True(aviso.ConfirmarRecebimento(Agora.AddMinutes(1)));
        Assert.False(aviso.ConfirmarRecebimento(Agora.AddMinutes(2)));
        Assert.Equal(Agora.AddMinutes(1), aviso.RecebidoEm);
    }
}
