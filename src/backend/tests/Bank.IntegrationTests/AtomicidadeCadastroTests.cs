using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.IntegrationTests;

/// <summary>
/// Fábrica em que a segunda gravação do cadastro falha depois de a primeira já ter sido executada: usuário (Identidade)
/// e carteira (núcleo antigo) são gravados por contextos diferentes na mesma transação (specs/018-modulo-identidade,
/// research R2), então qualquer um pode ir primeiro. Os interceptadores entram nos dois contextos, sem trocar a
/// conexão compartilhada.
/// </summary>
public sealed class FalhaNaCarteiraApiFactory : BankApiFactory
{
    public InterceptadorFalhaCarteira Interceptador { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.ConfigureDbContext<MensageriaDbContext>(opcoes => opcoes.AddInterceptors(Interceptador));
            services.ConfigureDbContext<IdentidadeDbContext>(opcoes => opcoes.AddInterceptors(Interceptador));
            services.ConfigureDbContext<ContasDbContext>(opcoes => opcoes.AddInterceptors(Interceptador));
        });
    }
}

public sealed class InterceptadorFalhaCarteira : DbCommandInterceptor
{
    private int _insercoesDeUsuario;
    private int _insercoesDeCarteira;
    private volatile bool _ativo;

    public bool Ativo
    {
        get => _ativo;
        set => _ativo = value;
    }

    /// <summary>Gravações do cadastro executadas antes da falha (usuário ou carteira, o que for primeiro).</summary>
    public int InsercoesAntesDaFalha => Volatile.Read(ref _insercoesDeUsuario) + Volatile.Read(ref _insercoesDeCarteira);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Verificar(command);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Verificar(command);
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    private void Verificar(DbCommand command)
    {
        if (!_ativo)
        {
            return;
        }

        // Tabelas com ou sem schema (identidade.usuarios depois da US4).
        if (command.CommandText.Contains("usuarios (", StringComparison.Ordinal) && command.CommandText.StartsWith("INSERT", StringComparison.Ordinal))
        {
            if (Volatile.Read(ref _insercoesDeCarteira) > 0)
            {
                throw new InvalidOperationException("Falha simulada ao inserir o usuário depois da carteira.");
            }

            Interlocked.Increment(ref _insercoesDeUsuario);
        }

        if (command.CommandText.Contains("carteiras (", StringComparison.Ordinal) && command.CommandText.StartsWith("INSERT", StringComparison.Ordinal))
        {
            if (Volatile.Read(ref _insercoesDeUsuario) > 0)
            {
                throw new InvalidOperationException("Falha simulada ao inserir a carteira depois do usuário.");
            }

            Interlocked.Increment(ref _insercoesDeCarteira);
        }
    }
}

/// <summary>SC-002 / FR-012: usuário e carteira são gravados atomicamente (RN-04).</summary>
public class AtomicidadeCadastroTests(FalhaNaCarteiraApiFactory factory) : IClassFixture<FalhaNaCarteiraApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FalhaAoInserirCarteira_NaoDeixaUsuarioSemCarteira()
    {
        using var client = factory.CreateClient();
        var email = Dados.Email();
        factory.Interceptador.Ativo = true;

        try
        {
            using var resposta = await client.PostAsJsonAsync(ApiBank.Registrar, Dados.CadastroPf(email), Ct);

            await ApiBank.AssertProblemaAsync(resposta, HttpStatusCode.InternalServerError);
        }
        finally
        {
            factory.Interceptador.Ativo = false;
        }

        Assert.True(factory.Interceptador.InsercoesAntesDaFalha > 0, "A primeira gravação do cadastro deveria ter sido executada antes da falha.");
        await using var identidade = factory.CriarContextoIdentidade();
        Assert.False(await identidade.Usuarios.AnyAsync(u => u.Email == email, Ct));
    }

    [Fact]
    public async Task SemFalha_TodoUsuarioTemExatamenteUmaCarteira()
    {
        using var client = factory.CreateClient();
        await ApiBank.RegistrarAsync(client, Dados.CadastroPf());
        await ApiBank.RegistrarAsync(client, Dados.CadastroPj());

        // Sem join entre schemas: cada contexto lê o seu, e a comparação é feita em memória (FR-019).
        await using var identidade = factory.CriarContextoIdentidade();
        await using var contexto = factory.CriarContextoContas();
        var ids = await identidade.Usuarios.Select(u => u.Id).ToListAsync(Ct);
        var donos = await contexto.Carteiras.Select(c => c.UsuarioId).ToListAsync(Ct);
        var usuarios = ids.Count;
        var carteiras = donos.Count;
        var usuariosSemUmaCarteira = ids.Count(id => donos.Count(d => d == id) != 1);

        Assert.True(usuarios >= 2);
        Assert.Equal(usuarios, carteiras);
        Assert.Equal(0, usuariosSemUmaCarteira);
    }
}
