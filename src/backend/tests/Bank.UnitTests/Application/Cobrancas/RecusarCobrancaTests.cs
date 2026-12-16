using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.UnitTests.Application.Cartoes;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cobrancas;

/// <summary>Recusa da cobrança direcionada pela destinatária (specs/030-cobrancas-recebidas, US3; FR-018 a FR-021; R3 a R5; T032).</summary>
public sealed class RecusarCobrancaTests : IDisposable
{
    private readonly BancoCartoes _banco = new();
    private readonly LoggerCapturado<RecusarCobranca> _log = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    private Task<Resultado<DetalheCobranca>> RecusarAsync(UsuarioId quem, string? cobrancaId) =>
        new RecusarCobranca(_banco, _banco, _banco.Bandeiras, _banco, _banco, _banco.Calendario, _banco.Relogio, _banco.MetricasCobrancas, _log)
            .ExecutarAsync(new RecusarCobrancaComando(quem, cobrancaId), Ct);

    [Fact]
    public async Task Pendente_Recusada_ComEventoEMetrica()
    {
        var pf = _banco.CriarPf();
        var cobranca = _banco.CriarCobranca(_banco.CriarPj(), 250m, pf.Id);

        var dados = (await RecusarAsync(pf.Id, cobranca.Id.ToString())).Valor.Dados;

        Assert.Equal((StatusCobranca.Recusada, (DateTimeOffset?)_banco.Relogio.Agora), (dados.Status, cobranca.RecusadaEm));
        var evento = Assert.IsType<CobrancaRecusada>(Assert.Single(_banco.Encerramentos));
        Assert.Equal((cobranca.LojistaUsuarioId, pf.Id, pf.NomeCompleto), (evento.LojistaUsuarioId, evento.DestinatarioUsuarioId, evento.DestinatarioNome));
        Assert.Single(_banco.Medicoes, m => m.Nome == "bank.cobrancas.recusadas");
        Assert.DoesNotContain(_log.Registros, r => r.Mensagem.Contains(pf.NomeCompleto, StringComparison.Ordinal));
    }

    [Fact]
    public async Task InexistentePorLinkOuDeOutra_NaoEncontrada_SemAlterar()
    {
        var pf = _banco.CriarPf();
        var direcionada = _banco.CriarCobranca(_banco.CriarPj(), 250m, pf.Id);
        var porLink = _banco.CriarCobranca(_banco.CriarPj());
        var outra = _banco.CriarPf();

        foreach (var id in new[] { Guid.NewGuid().ToString(), porLink.Id.ToString(), direcionada.Id.ToString() })
        {
            Assert.Equal(ErrosCobranca.NaoEncontrada, Assert.Single((await RecusarAsync(outra.Id, id)).Erros));
        }

        Assert.Equal((StatusCobranca.Pendente, StatusCobranca.Pendente), (porLink.Status, direcionada.Status));
        Assert.Empty(_banco.Encerramentos);
    }

    [Fact]
    public async Task Repetida_NaoPendente_UmEventoSo()
    {
        var pf = _banco.CriarPf();
        var cobranca = _banco.CriarCobranca(_banco.CriarPj(), 250m, pf.Id);
        await RecusarAsync(pf.Id, cobranca.Id.ToString());

        Assert.Equal(ErrosCobranca.NaoPendente, Assert.Single((await RecusarAsync(pf.Id, cobranca.Id.ToString())).Erros));
        Assert.Single(_banco.Encerramentos);
        Assert.Single(_banco.Medicoes, m => m.Nome == "bank.cobrancas.recusadas");
    }

    [Fact]
    public async Task IdentificadorInvalido_OuUsuarioInexistente()
    {
        Assert.Equal("cobrancaId", Assert.Single((await RecusarAsync(_banco.CriarPf().Id, "x")).Erros).Campo);
        Assert.Equal(ErrosIdentidade.UsuarioNaoEncontrado, Assert.Single((await RecusarAsync(UsuarioId.De(Guid.NewGuid()), Guid.NewGuid().ToString())).Erros));
    }

    [Fact]
    public async Task Falha_DesfazATransacao_SemEvento()
    {
        var pf = _banco.CriarPf();
        var cobranca = _banco.CriarCobranca(_banco.CriarPj(), 250m, pf.Id);
        _banco.FalharAoBloquear = cobranca.Id.Valor;

        await Assert.ThrowsAsync<InvalidOperationException>(() => RecusarAsync(pf.Id, cobranca.Id.ToString()));

        Assert.Equal((1, 0), (_banco.Desfeitas, _banco.Encerramentos.Count));
    }
}
