using System.Net;
using Microsoft.AspNetCore.Hosting;
using Npgsql;
using static Bandeira.Tests.Integracao.ApiBandeira;

namespace Bandeira.Tests.Integracao;

/// <summary>Bandeira que reusa um banco que outra instância já migrou.</summary>
public sealed class BandeiraNoMesmoBancoFactory(string connectionString) : BandeiraFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("ConnectionStrings:Bandeira", connectionString);
    }
}

/// <summary>
/// Reinício da bandeira (achado no e2e da spec 025): a segunda partida lê o histórico de migrations no mesmo schema em
/// que a primeira o gravou, não recria as tabelas e mantém os dados.
/// </summary>
public class ReinicioTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SegundaPartida_NoMesmoBanco_SobeEMantemOsCartoes()
    {
        Guid cartaoId;
        string connectionString;
        await using (var primeira = new BandeiraFactory())
        {
            await ((IAsyncLifetime)primeira).InitializeAsync();
            connectionString = primeira.ConnectionString;
            cartaoId = Id(await RegistrarAsync(primeira.ClienteBank, NovoNumero()), "cartaoId");
        }

        await using var segunda = new BandeiraNoMesmoBancoFactory(connectionString);
        using var resposta = await segunda.ClienteBank.GetAsync(new Uri($"/v1/cartoes/{cartaoId}", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        await using var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync(Ct);
        await using var comando = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.tables WHERE table_name = '__EFMigrationsHistory'", conexao);
        Assert.Equal(1L, (long)(await comando.ExecuteScalarAsync(Ct))!);
    }
}
