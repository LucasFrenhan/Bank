using Bank.SharedKernel.Aplicacao;

namespace Bank.UnitTests.SharedKernel;

/// <summary>
/// Assinatura de eventos declarada pelo módulo (specs/024-remover-nucleo-antigo, research R4;
/// contracts/assinatura-de-eventos.md): campos obrigatórios e fila com o sufixo <c>.fila</c>, de onde a mensageria
/// deriva DLQ e filas de espera.
/// </summary>
public class AssinaturaDeEventosTests
{
    [Theory]
    [InlineData("", "dominio.teste.fila", "teste.ocorrido")]
    [InlineData("  ", "dominio.teste.fila", "teste.ocorrido")]
    [InlineData("x-consumidor", "", "teste.ocorrido")]
    [InlineData("x-consumidor", " ", "teste.ocorrido")]
    [InlineData("x-consumidor", "dominio.teste.fila", "")]
    [InlineData("x-consumidor", "dominio.teste.fila", "   ")]
    public void CampoVazio_Lanca(string nomeConsumidor, string fila, string routingKey)
    {
        Assert.Throws<ArgumentException>(() => new AssinaturaDeEventos(nomeConsumidor, fila, routingKey, ComFilasEspera: true));
    }

    [Theory]
    [InlineData("dominio.teste")]
    [InlineData("dominio.teste.dlq")]
    [InlineData("dominio.teste.FILA")]
    public void FilaSemSufixo_Lanca(string fila)
    {
        var excecao = Assert.Throws<ArgumentException>(() => new AssinaturaDeEventos("x-consumidor", fila, "teste.ocorrido", ComFilasEspera: false));

        Assert.Contains(".fila", excecao.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AssinaturaValida_GuardaOsValores()
    {
        var assinatura = new AssinaturaDeEventos("x-consumidor", "dominio.teste.fila", "teste.ocorrido", ComFilasEspera: true);

        Assert.Equal(
            ("x-consumidor", "dominio.teste.fila", "teste.ocorrido", true),
            (assinatura.NomeConsumidor, assinatura.Fila, assinatura.RoutingKey, assinatura.ComFilasEspera));
    }

    [Fact]
    public void IntervalosProprios_SaoOpcionais()
    {
        Assert.Null(new AssinaturaDeEventos("x-consumidor", "dominio.teste.fila", "teste.ocorrido", ComFilasEspera: true).IntervalosNovaTentativaMs);
    }

    [Fact]
    public void IntervalosProprios_PositivosECrescentes_RepeticaoPermitida()
    {
        var assinatura = new AssinaturaDeEventos("x-consumidor", "dominio.teste.fila", "teste.ocorrido", ComFilasEspera: true)
        {
            IntervalosNovaTentativaMs = [5000, 30000, 3600000, 3600000],
        };

        Assert.Equal([5000, 30000, 3600000, 3600000], assinatura.IntervalosNovaTentativaMs);
    }

    private static readonly int[] ComZero = [0, 1000];
    private static readonly int[] Negativo = [-1];
    private static readonly int[] Decrescente = [2000, 1000];

    public static TheoryData<int[]> IntervalosInvalidos() => new(Array.Empty<int>(), ComZero, Negativo, Decrescente);

    [Theory]
    [MemberData(nameof(IntervalosInvalidos))]
    public void IntervalosProprios_Invalidos_Lancam(int[] intervalos)
    {
        Assert.Throws<ArgumentException>(() => new AssinaturaDeEventos("x-consumidor", "dominio.teste.fila", "teste.ocorrido", ComFilasEspera: true)
        {
            IntervalosNovaTentativaMs = intervalos,
        });
    }
}
