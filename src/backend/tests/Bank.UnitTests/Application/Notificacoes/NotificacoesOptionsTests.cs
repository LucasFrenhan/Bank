using Bank.Modulos.Notificacoes.Infrastructure.Retencao;

namespace Bank.UnitTests.Application.Notificacoes;

/// <summary>Retenção das notificações ao cliente, validada na inicialização (specs/028-notificacoes-clientes, FR-022; R11).</summary>
public sealed class NotificacoesOptionsTests
{
    private static readonly ValidadorNotificacoesOptions Validador = new();

    [Fact]
    public void Padroes_NoventaDiasEUmaHora()
    {
        var opcoes = new NotificacoesOptions();

        Assert.True(Validador.Validate(null, opcoes).Succeeded);
        Assert.Equal(90, opcoes.RetencaoDias);
        Assert.Equal(TimeSpan.FromHours(1), opcoes.IntervaloLimpeza);
        var agora = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(agora.AddDays(-90), opcoes.Corte(agora));
    }

    [Fact]
    public void UmDia_Valido() =>
        Assert.True(Validador.Validate(null, new NotificacoesOptions { RetencaoDias = 1 }).Succeeded);

    [Theory]
    [InlineData(0, 3600, "RetencaoDias")]
    [InlineData(-1, 3600, "RetencaoDias")]
    [InlineData(90, 0, "IntervaloLimpeza")]
    [InlineData(90, -5, "IntervaloLimpeza")]
    public void Invalidos_FalhamIdentificandoAChave(int retencao, int intervaloSegundos, string chave)
    {
        var resultado = Validador.Validate(null, new NotificacoesOptions
        {
            RetencaoDias = retencao,
            IntervaloLimpeza = TimeSpan.FromSeconds(intervaloSegundos),
        });

        Assert.True(resultado.Failed);
        Assert.Contains(chave, resultado.FailureMessage, StringComparison.Ordinal);
    }
}
