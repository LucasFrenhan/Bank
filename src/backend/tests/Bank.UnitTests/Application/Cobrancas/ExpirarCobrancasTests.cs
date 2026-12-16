using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.Modulos.Cobrancas.Domain;
using Bank.UnitTests.Application.Cartoes;
using Bank.UnitTests.Application.Transferencias;

namespace Bank.UnitTests.Application.Cobrancas;

/// <summary>Rotina de expiração das cobranças direcionadas (specs/030-cobrancas-recebidas, US5; FR-004; R8; T049).</summary>
public sealed class ExpirarCobrancasTests : IDisposable
{
    private readonly BancoCartoes _banco = new(); // 24/11/2026; o prazo padrão, 7 dias, vai até 01/12
    private readonly LoggerCapturado<ExpirarCobrancas> _logger = new();

    public void Dispose() => _banco.Dispose();

    /// <summary>Executa às 00:00 de Brasília do dia.</summary>
    private Task<ResumoExpiracao> ExpirarAsync(int ano, int mes, int dia)
    {
        _banco.Relogio.Agora = new DateTimeOffset(ano, mes, dia, 3, 0, 0, TimeSpan.Zero);
        return _banco.ExpirarCobrancas(_logger).ExecutarAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task NoDiaSeguinteAoPrazo_ExpiraUmaVez_ComEventoMetricaELogSemNome()
    {
        var pf = _banco.CriarPf();
        var cobranca = _banco.CriarCobranca(_banco.CriarPj(), 250m, pf.Id);
        var porLink = _banco.CriarCobranca(_banco.CriarPj());

        Assert.Equal(new ResumoExpiracao(0, 0), await ExpirarAsync(2026, 12, 1));
        Assert.Equal(new ResumoExpiracao(1, 0), await ExpirarAsync(2026, 12, 2));
        Assert.Equal(new ResumoExpiracao(0, 0), await ExpirarAsync(2026, 12, 3));

        Assert.Equal((StatusCobranca.Expirada, StatusCobranca.Pendente), (cobranca.Status, porLink.Status));
        var evento = Assert.IsType<CobrancaExpirada>(Assert.Single(_banco.Encerramentos));
        Assert.Equal((cobranca.Id, pf.NomeCompleto, new DateOnly(2026, 12, 1)), (evento.CobrancaId, evento.DestinatarioNome, evento.ValidaAte));
        Assert.Single(_banco.Medicoes, m => m.Nome == "bank.cobrancas.expiradas");
        Assert.DoesNotContain(_logger.Registros, r => r.Mensagem.Contains(pf.NomeCompleto, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(2026, 12, 5)] // sábado
    [InlineData(2026, 12, 6)] // domingo
    [InlineData(2026, 12, 25)] // Natal
    public async Task ExpiraTambemSemExpedienteBancario(int ano, int mes, int dia)
    {
        _banco.CriarCobranca(_banco.CriarPj(), 250m, _banco.CriarPf().Id);

        Assert.Equal(new ResumoExpiracao(1, 0), await ExpirarAsync(ano, mes, dia));
    }

    [Fact]
    public async Task FalhaDeUma_NaoImpedeAsOutras_ETentaDeNovoNaRodadaSeguinte()
    {
        var pf = _banco.CriarPf();
        var (a, b) = (_banco.CriarCobranca(_banco.CriarPj(), 10m, pf.Id), _banco.CriarCobranca(_banco.CriarPj(), 20m, pf.Id));
        _banco.FalharAoBloquear = a.Id.Valor;

        Assert.Equal(new ResumoExpiracao(1, 1), await ExpirarAsync(2026, 12, 2));
        Assert.Equal((StatusCobranca.Pendente, StatusCobranca.Expirada), (a.Status, b.Status));
        Assert.Single(_banco.Medicoes, m => m.Nome == "bank.processamento.falhas" && m.Tags["etapa"] == "expiracao");

        _banco.FalharAoBloquear = null;
        Assert.Equal(new ResumoExpiracao(1, 0), await ExpirarAsync(2026, 12, 2));
        Assert.Equal(2, _banco.Encerramentos.Count);
    }

    [Fact]
    public async Task EncerradaEnquantoARodadaEsperavaOBloqueio_NaoExpira()
    {
        var cobranca = _banco.CriarCobranca(_banco.CriarPj(), 10m, _banco.CriarPf().Id);
        _banco.AoBloquear = () =>
        {
            _banco.AoBloquear = null;
            cobranca.Cancelar(CartoesDeTeste.Agora, CartoesDeTeste.Hoje, "Cafeteria Ltda");
        };

        Assert.Equal(new ResumoExpiracao(0, 0), await ExpirarAsync(2026, 12, 2));
        Assert.Equal(StatusCobranca.Cancelada, cobranca.Status);
        Assert.Empty(_banco.Encerramentos);
    }
}
