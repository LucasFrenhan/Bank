using Bank.Modulos.Identidade.Contratos;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.IntegrationTests;

/// <summary>Porta de Identidade implementada pelo módulo Contas (specs/018-modulo-identidade, research R5; specs/019-modulo-contas, R9).</summary>
public class CarteiraDoTitularTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UsuarioCadastrado_DevolveACarteiraDele()
    {
        using var client = factory.CreateClient();
        var cadastro = await ApiBank.RegistrarAsync(client, Dados.CadastroPf());
        await using var escopo = factory.CriarEscopo();
        var porta = escopo.ServiceProvider.GetRequiredService<ICarteiraDoTitular>();

        var carteira = await porta.ObterCarteiraIdAsync(UsuarioId.De(cadastro.GetProperty("usuarioId").GetGuid()), Ct);

        Assert.Equal(cadastro.GetProperty("carteiraId").GetGuid(), carteira);
    }

    [Fact]
    public async Task UsuarioInexistente_Nulo()
    {
        _ = factory.Server;
        await using var escopo = factory.CriarEscopo();
        var porta = escopo.ServiceProvider.GetRequiredService<ICarteiraDoTitular>();

        Assert.Null(await porta.ObterCarteiraIdAsync(UsuarioId.Novo(DateTimeOffset.UtcNow), Ct));
    }
}
