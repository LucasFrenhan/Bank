using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>
/// Expiração do estorno sem decisão da bandeira (specs/027-pagamento-parcial-estorno, research R7; T056): depois de
/// <c>Cartoes:Estorno:ExpiraApos</c> desde o envio, o estorno aguardando expira e Cobranças desfaz o efeito; sem envio
/// gravado, não expira.
/// </summary>
public sealed class ExpirarEstornosTests : IDisposable
{
    private readonly BancoCartoes _banco = new();
    private readonly List<string> _chamadas = [];
    private readonly ReacaoGravada _reacao;

    public ExpirarEstornosTests() => _reacao = new ReacaoGravada(_chamadas);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task AguardandoHaMaisDe48h_Expira_ComConcluir()
    {
        var (compra, _) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        var expirar = _banco.ExpirarEstornos(_reacao);

        _banco.Relogio.Agora = _banco.Relogio.Agora.AddHours(48);
        Assert.Empty(await expirar.ListarAsync(Ct));
        Assert.False(await expirar.ExpirarAsync(estorno.Id, Ct));

        _banco.Relogio.Agora = _banco.Relogio.Agora.AddMinutes(1);
        Assert.Equal([estorno.Id], await expirar.ListarAsync(Ct));
        _banco.AoBloquear = () => _chamadas.Add("bloquear");
        Assert.True(await expirar.ExpirarAsync(estorno.Id, Ct));

        Assert.Equal((SituacaoEstorno.Expirado, _banco.Relogio.Agora), (estorno.Estado, estorno.DecididoEm!.Value));
        Assert.Equal(["preparar", "bloquear", "concluir"], _chamadas.Skip(1)); // a primeira tentativa, no prazo, só preparou
        var decisao = Assert.Single(_reacao.Decisoes);
        Assert.Equal((EstadoEstorno.Expirado, false, compra.CobrancaId), (decisao.Estado, decisao.Tardia, decisao.Cobranca));
        Assert.Contains(_banco.Medicoes, m => m.Nome == "bank.cartoes.estornos" && m.Tags["resultado"] == "expirado");
        Assert.Empty(await expirar.ListarAsync(Ct));
    }

    [Fact]
    public async Task SemEnvioGravado_NaoExpira()
    {
        var (compra, _) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra, enviado: false);
        _banco.Relogio.Agora = _banco.Relogio.Agora.AddDays(5);
        var expirar = _banco.ExpirarEstornos(_reacao);

        Assert.Empty(await expirar.ListarAsync(Ct));
        Assert.False(await expirar.ExpirarAsync(estorno.Id, Ct));
        Assert.Equal(SituacaoEstorno.AguardandoBandeira, estorno.Estado);
        Assert.Empty(_reacao.Decisoes);
    }

    [Fact]
    public async Task JaDecididoOuInexistente_NaoExpira()
    {
        var (compra, _) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        Assert.True(estorno.Recusar("cartao-cancelado", _banco.Relogio.Agora).Sucesso);
        _banco.Relogio.Agora = _banco.Relogio.Agora.AddDays(5);
        var expirar = _banco.ExpirarEstornos(_reacao);

        Assert.False(await expirar.ExpirarAsync(estorno.Id, Ct));
        Assert.False(await expirar.ExpirarAsync(EstornoId.Novo(_banco.Relogio.Agora), Ct));
        Assert.Equal(SituacaoEstorno.Recusado, estorno.Estado);
        Assert.Empty(_reacao.Decisoes);
    }

    [Fact]
    public async Task PrazoConfiguravel()
    {
        var (compra, _) = await CenarioEstorno.CompraPagaAsync(_banco);
        var estorno = await CenarioEstorno.SolicitarAsync(_banco, compra);
        _banco.Opcoes.Estorno.ExpiraApos = TimeSpan.FromHours(1);
        _banco.Relogio.Agora = _banco.Relogio.Agora.AddHours(2);

        Assert.True(await _banco.ExpirarEstornos(_reacao).ExpirarAsync(estorno.Id, Ct));
    }
}
