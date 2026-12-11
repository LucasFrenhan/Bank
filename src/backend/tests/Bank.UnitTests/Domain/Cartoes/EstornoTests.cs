using Bank.Modulos.Cartoes.Domain;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>
/// Transições do estorno (specs/027-pagamento-parcial-estorno, data-model §1; research R7; T010): a decisão é imutável, a
/// repetição da mesma decisão não muda nada, e o expirado ainda pode ser aprovado (tardia).
/// </summary>
public class EstornoTests
{
    private static readonly DateTimeOffset Agora = CartoesDeTeste.Agora;

    [Fact]
    public void PeloCobrador_AguardaABandeira_ComOsDadosDaCompra()
    {
        var compra = Compra(300m);
        var chave = Guid.NewGuid();

        var estorno = Estorno.PeloCobrador(compra, chave, Agora);

        Assert.Equal((SituacaoEstorno.AguardandoBandeira, OrigemDoEstorno.Cobrador, chave), (estorno.Estado, estorno.Origem, estorno.ChaveIdempotencia));
        Assert.Equal((compra.Id, compra.CartaoId, compra.CobrancaId, compra.Total, Agora), (estorno.CompraId, estorno.CartaoId, estorno.CobrancaId, estorno.Valor, estorno.SolicitadoEm));
        Assert.Null(estorno.EstornoBandeiraId);
        Assert.Null(estorno.EnviadoEm);
        Assert.Null(estorno.DecididoEm);
        Assert.True(estorno.Ativo);
        Assert.Throws<ArgumentException>(() => Estorno.PeloCobrador(compra, Guid.Empty, Agora));
    }

    [Fact]
    public void PelaBandeira_NasceAprovado_SemChave()
    {
        var bandeira = EstornoBandeiraId.De(Guid.NewGuid());

        var estorno = Estorno.PelaBandeira(Compra(), bandeira, Agora.AddMinutes(-1), Agora);

        Assert.Equal((SituacaoEstorno.Aprovado, OrigemDoEstorno.Bandeira, bandeira), (estorno.Estado, estorno.Origem, estorno.EstornoBandeiraId));
        Assert.Null(estorno.ChaveIdempotencia);
        Assert.Equal((Agora.AddMinutes(-1), Agora), (estorno.DecididoEm, estorno.EnviadoEm));
    }

    [Fact]
    public void MarcarEnviado_UmaVez_RepeticaoComOMesmoId()
    {
        var estorno = Aguardando();
        var bandeira = EstornoBandeiraId.De(Guid.NewGuid());

        Assert.True(estorno.MarcarEnviado(bandeira, Agora).Sucesso);
        Assert.True(estorno.MarcarEnviado(bandeira, Agora.AddMinutes(5)).Sucesso);

        Assert.Equal((bandeira, Agora), (estorno.EstornoBandeiraId, estorno.EnviadoEm));
        Assert.Equal(ErrosEstorno.OutroIdNaBandeira, Assert.Single(estorno.MarcarEnviado(EstornoBandeiraId.De(Guid.NewGuid()), Agora).Erros));
    }

    [Fact]
    public void Aprovar_Aguardando_RepeticaoNaoMuda()
    {
        var estorno = Aguardando();

        Assert.Equal(new AprovacaoEstorno(false, false), estorno.Aprovar(Agora).Valor);
        Assert.Equal(new AprovacaoEstorno(true, false), estorno.Aprovar(Agora.AddHours(1)).Valor);

        Assert.Equal((SituacaoEstorno.Aprovado, Agora), (estorno.Estado, estorno.DecididoEm));
        Assert.True(estorno.Ativo);
    }

    [Fact]
    public void Recusar_Aguardando_GuardaOMotivo_RepeticaoNaoMuda()
    {
        var estorno = Aguardando();

        Assert.True(estorno.Recusar("Prazo da loja", Agora).Valor);
        Assert.False(estorno.Recusar("Outro", Agora.AddHours(1)).Valor);

        Assert.Equal((SituacaoEstorno.Recusado, "Prazo da loja", Agora), (estorno.Estado, estorno.Motivo, estorno.DecididoEm));
        Assert.False(estorno.Ativo);
        var longo = Aguardando();
        longo.Recusar(new string('x', 250), Agora);
        Assert.Equal(200, longo.Motivo!.Length);
    }

    [Fact]
    public void Expirar_SoAguardando()
    {
        var estorno = Aguardando();

        Assert.True(estorno.Expirar(Agora).Sucesso);

        Assert.Equal((SituacaoEstorno.Expirado, Agora), (estorno.Estado, estorno.DecididoEm));
        Assert.False(estorno.Ativo);
        Assert.Equal(ErrosEstorno.JaDecidido, Assert.Single(estorno.Expirar(Agora).Erros));
    }

    [Fact]
    public void Aprovar_Expirado_Tardia()
    {
        var estorno = Aguardando();
        estorno.Expirar(Agora);

        Assert.Equal(new AprovacaoEstorno(false, true), estorno.Aprovar(Agora.AddDays(1)).Valor);

        Assert.Equal((SituacaoEstorno.Aprovado, Agora.AddDays(1)), (estorno.Estado, estorno.DecididoEm));
    }

    [Fact]
    public void TransicoesInvalidas_JaDecidido()
    {
        var aprovado = Aguardando();
        aprovado.Aprovar(Agora);
        var recusado = Aguardando();
        recusado.Recusar("Não", Agora);
        var expirado = Aguardando();
        expirado.Expirar(Agora);

        Assert.Equal(ErrosEstorno.JaDecidido, Assert.Single(aprovado.Recusar("Não", Agora).Erros));
        Assert.Equal(ErrosEstorno.JaDecidido, Assert.Single(aprovado.Expirar(Agora).Erros));
        Assert.Equal(ErrosEstorno.JaDecidido, Assert.Single(recusado.Aprovar(Agora).Erros));
        Assert.Equal(ErrosEstorno.JaDecidido, Assert.Single(recusado.Expirar(Agora).Erros));
        Assert.Equal(ErrosEstorno.JaDecidido, Assert.Single(expirado.Recusar("Não", Agora).Erros));
        Assert.Equal(ErrosEstorno.JaDecidido, Assert.Single(recusado.MarcarEnviado(EstornoBandeiraId.De(Guid.NewGuid()), Agora).Erros));
        Assert.Equal((SituacaoEstorno.Aprovado, SituacaoEstorno.Recusado, SituacaoEstorno.Expirado), (aprovado.Estado, recusado.Estado, expirado.Estado));
    }

    private static Estorno Aguardando() => Estorno.PeloCobrador(Compra(), Guid.NewGuid(), Agora);

    private static CompraCartao Compra(decimal valor = 100m)
    {
        var cartao = CartoesDeTeste.Cartao();
        return CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(valor), cartao, CartoesDeTeste.Fatura(cartao)).Compra;
    }
}
