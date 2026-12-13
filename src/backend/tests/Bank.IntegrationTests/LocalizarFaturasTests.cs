using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiNotificacoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Localização das faturas pelo contrato público de Cartões 1.4.0 contra o PostgreSQL (specs/029-notificacoes-frontend,
/// contracts/bank-api.md §3; research R2; T007).
/// </summary>
public class LocalizarFaturasTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FaturasDoTitular_CompetenciaESequencia_OutrasFicamFora()
    {
        using var client = factory.CreateClient();
        var ana = await CriarPfAsync(client);
        var bruno = await CriarPfAsync(client);
        var faturas = await GravarFaturasAsync(factory, ana.UsuarioId, (new DateOnly(2026, 12, 1), 1), (new DateOnly(2026, 12, 1), 2), (new DateOnly(2027, 1, 1), 1));
        var daOutra = (await GravarFaturasAsync(factory, bruno.UsuarioId, (new DateOnly(2026, 12, 1), 1)))[0];
        var inexistente = Guid.CreateVersion7();

        await using var escopo = factory.CriarEscopo();
        var consultas = escopo.ServiceProvider.GetRequiredService<IConsultasCartoes>();
        var pedidas = faturas.Append(daOutra).Append(inexistente).Select(f => new ReferenciaFatura(f)).ToList();

        var localizadas = await consultas.LocalizarFaturasAsync(UsuarioId.De(ana.UsuarioId), pedidas, Ct);

        Assert.Equal(3, localizadas.Count);
        Assert.Equal(new LocalizacaoFatura(new ReferenciaFatura(faturas[0]), "2026-12", 1), localizadas[new ReferenciaFatura(faturas[0])]);
        Assert.Equal(new LocalizacaoFatura(new ReferenciaFatura(faturas[1]), "2026-12", 2), localizadas[new ReferenciaFatura(faturas[1])]);
        Assert.Equal(new LocalizacaoFatura(new ReferenciaFatura(faturas[2]), "2027-01", 1), localizadas[new ReferenciaFatura(faturas[2])]);
        Assert.False(localizadas.ContainsKey(new ReferenciaFatura(daOutra)));
        Assert.False(localizadas.ContainsKey(new ReferenciaFatura(inexistente)));
    }

    [Fact]
    public async Task ColecaoVazia_DevolveVazio()
    {
        await using var escopo = factory.CriarEscopo();
        var consultas = escopo.ServiceProvider.GetRequiredService<IConsultasCartoes>();

        Assert.Empty(await consultas.LocalizarFaturasAsync(UsuarioId.De(Guid.CreateVersion7()), [], Ct));
    }
}
