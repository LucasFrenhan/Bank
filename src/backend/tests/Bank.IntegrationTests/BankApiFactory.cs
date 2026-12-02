using System.Security.Cryptography;
using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Cobrancas.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;
using Bank.Modulos.Notificacoes.Infrastructure.Persistencia;
using Bank.Modulos.Transferencias.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.IntegrationTests;

/// <summary>
/// Hospeda a API em memória no ambiente <c>Testing</c> (habilita os endpoints de teste e
/// desliga a exportação OTLP — specs/002-setup-api, research R5 e R7), com PostgreSQL real em
/// contêiner e banco exclusivo por fábrica, migrations aplicadas na inicialização
/// (<c>appsettings.Testing.json</c>) e chave JWT aleatória (specs/003-usuarios-carteiras, R4, R10).
/// </summary>
public class BankApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private string? _connectionString;

    /// <summary>Chave de assinatura JWT desta fábrica (para os testes forjarem tokens).</summary>
    public string ChaveJwt { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    /// <summary>Chave de derivação dos cartões desta fábrica (specs/014-cartao-credito-cobrancas, R1).</summary>
    public string ChaveCartoes { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    /// <summary>Bandeira simulada desta fábrica (specs/025-bandeira-externa, T037), compartilhada com o Worker do ambiente.</summary>
    public Simulacao.BandeiraSimulada Bandeira { get; } = new();

    public const string UrlBandeira = "https://bandeira.teste";
    public const string ChaveApiBandeira = "chave-de-teste-da-bandeira-0123456789";

    public string ConnectionString => _connectionString
        ?? throw new InvalidOperationException("A fábrica ainda não foi inicializada.");

    public async ValueTask InitializeAsync()
    {
        _connectionString = await PostgresCompartilhado.CriarConnectionStringAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Bank", ConnectionString);
        builder.UseSetting("Jwt:ChaveAssinatura", ChaveJwt);
        builder.UseSetting("Cartoes:ChaveDerivacao", ChaveCartoes);
        builder.UseSetting("Cartoes:Bandeira:Url", UrlBandeira);
        builder.UseSetting("Cartoes:Bandeira:ChaveApi", ChaveApiBandeira);
        builder.ConfigureTestServices(servicos => UsarBandeiraSimulada(servicos, Bandeira));
    }

    /// <summary>Troca o handler primário do cliente da bandeira pela simulada (T037).</summary>
    internal static void UsarBandeiraSimulada(IServiceCollection servicos, Simulacao.BandeiraSimulada bandeira) =>
        servicos.AddHttpClient(Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna.ClienteBandeira.NomeCliente)
            .ConfigurePrimaryHttpMessageHandler(() => bandeira);

    /// <summary>Abre um contexto direto no banco desta fábrica (asserções sobre a base).</summary>
    internal MensageriaDbContext CriarContexto()
    {
        _ = Server; // garante a API iniciada (e as migrations aplicadas)
        return new MensageriaDbContext(new DbContextOptionsBuilder<MensageriaDbContext>().UseNpgsql(ConnectionString).Options);
    }

    /// <summary>
    /// Abre um contexto de Identidade direto no banco desta fábrica: usuários, sessões e credenciais
    /// (specs/018-modulo-identidade, research R11).
    /// </summary>
    internal IdentidadeDbContext CriarContextoIdentidade()
    {
        _ = Server;
        return new IdentidadeDbContext(new DbContextOptionsBuilder<IdentidadeDbContext>().UseNpgsql(ConnectionString).Options);
    }

    /// <summary>
    /// Abre um contexto de Contas direto no banco desta fábrica: carteiras, lançamentos, bancos e contas externas
    /// (specs/019-modulo-contas, research R13).
    /// </summary>
    internal ContasDbContext CriarContextoContas()
    {
        _ = Server;
        return new ContasDbContext(new DbContextOptionsBuilder<ContasDbContext>().UseNpgsql(ConnectionString).Options);
    }

    /// <summary>
    /// Abre um contexto de Transferências direto no banco desta fábrica (specs/020-modulo-transferencias, research R10).
    /// </summary>
    internal TransferenciasDbContext CriarContextoTransferencias()
    {
        _ = Server;
        return new TransferenciasDbContext(new DbContextOptionsBuilder<TransferenciasDbContext>().UseNpgsql(ConnectionString).Options);
    }

    /// <summary>
    /// Abre um contexto de Cartões direto no banco desta fábrica: bandeiras, cartões, autorizações, compras, faturas e
    /// lançamentos (specs/021-modulo-cartoes, research R12).
    /// </summary>
    internal CartoesDbContext CriarContextoCartoes()
    {
        _ = Server;
        return new CartoesDbContext(new DbContextOptionsBuilder<CartoesDbContext>().UseNpgsql(ConnectionString).Options);
    }

    /// <summary>
    /// Abre um contexto de Cobranças direto no banco desta fábrica: cobranças e recebíveis (specs/022-modulo-cobrancas,
    /// research R7).
    /// </summary>
    internal CobrancasDbContext CriarContextoCobrancas()
    {
        _ = Server;
        return new CobrancasDbContext(new DbContextOptionsBuilder<CobrancasDbContext>().UseNpgsql(ConnectionString).Options);
    }

    /// <summary>
    /// Abre um contexto de Notificações direto no banco desta fábrica: notificações de auditoria
    /// (specs/023-modulo-notificacoes, research R9).
    /// </summary>
    internal NotificacoesDbContext CriarContextoNotificacoes()
    {
        _ = Server;
        return new NotificacoesDbContext(new DbContextOptionsBuilder<NotificacoesDbContext>().UseNpgsql(ConnectionString).Options);
    }

    /// <summary>Escopo de serviços da API (para obter serviços registrados nos testes).</summary>
    public AsyncServiceScope CriarEscopo() => Services.CreateAsyncScope();
}
