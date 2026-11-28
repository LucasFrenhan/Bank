using Bank.SharedKernel.Aplicacao;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Bank.SharedKernel.Infrastructure.Persistencia;

/// <summary>
/// Banco compartilhado pelos contextos de dados do núcleo antigo e dos módulos (specs/018-modulo-identidade,
/// research R2; contracts/unidade-de-trabalho.md): uma conexão por escopo, usada por todos os <c>DbContext</c>
/// registrados por <see cref="AddContextoDeDados{TContexto}"/>, para que <see cref="IUnidadeDeTrabalho"/> abranja
/// todos numa única transação.
/// </summary>
public static class BancoCompartilhado
{
    /// <summary>Connection string usada pelo núcleo antigo e pelos módulos (<c>ConnectionStrings:Bank</c>).</summary>
    public const string NomeConnectionString = "Bank";

    /// <summary>
    /// <see cref="NpgsqlDataSource"/> singleton, uma <see cref="NpgsqlConnection"/> por escopo e a unidade de trabalho.
    /// Idempotente: o núcleo antigo e cada módulo chamam.
    /// </summary>
    public static IServiceCollection AddBancoCompartilhado(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.TryAddSingleton(sp => NpgsqlDataSource.Create(
            sp.GetRequiredService<IConfiguration>().GetConnectionString(NomeConnectionString)
            ?? throw new InvalidOperationException($"ConnectionStrings:{NomeConnectionString} é obrigatória.")));
        servicos.TryAddScoped(sp => sp.GetRequiredService<NpgsqlDataSource>().CreateConnection());
        servicos.TryAddScoped<IUnidadeDeTrabalho, UnidadeDeTrabalhoCompartilhada>();
        servicos.TryAddSingleton(TimeProvider.System);

        return servicos;
    }

    /// <summary>
    /// Registra o <typeparamref name="TContexto"/> sobre a conexão do escopo e o inscreve na unidade de trabalho. Os
    /// participantes gravam na ordem de registro.
    /// </summary>
    public static IServiceCollection AddContextoDeDados<TContexto>(
        this IServiceCollection servicos, Action<NpgsqlDbContextOptionsBuilder>? npgsql = null)
        where TContexto : DbContext
    {
        ArgumentNullException.ThrowIfNull(servicos);

        servicos.AddDbContext<TContexto>((sp, opcoes) => opcoes.UseNpgsql(sp.GetRequiredService<NpgsqlConnection>(), npgsql));
        servicos.TryAddEnumerable(ServiceDescriptor.Scoped<IParticipanteUnidadeDeTrabalho, ParticipanteUnidadeDeTrabalho<TContexto>>());

        return servicos;
    }
}

/// <summary>Um contexto de dados inscrito na unidade de trabalho compartilhada.</summary>
internal interface IParticipanteUnidadeDeTrabalho
{
    DbContext Contexto { get; }
}

internal sealed class ParticipanteUnidadeDeTrabalho<TContexto>(TContexto contexto) : IParticipanteUnidadeDeTrabalho
    where TContexto : DbContext
{
    public DbContext Contexto => contexto;
}
