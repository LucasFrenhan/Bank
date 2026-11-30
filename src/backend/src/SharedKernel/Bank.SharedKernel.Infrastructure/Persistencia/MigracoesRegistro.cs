using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Bank.SharedKernel.Infrastructure.Persistencia;

/// <summary>
/// Histórico e objetos que um contexto herda de fora do próprio schema (specs/024-remover-nucleo-antigo, research R7;
/// contracts/migracoes-na-inicializacao.md). Só a mensageria tem, porque herda o <c>public</c> do núcleo antigo. A
/// implementação usa SQL fixo do próprio contexto; o coordenador não monta SQL.
/// </summary>
public interface ILegadoDeMigracoes<in TContexto>
    where TContexto : DbContext
{
    /// <summary>Ids do histórico legado, ou <c>null</c> se ele não existe.</summary>
    Task<IReadOnlyCollection<string>?> LerHistoricoAsync(TContexto contexto, CancellationToken cancellationToken);

    /// <summary>
    /// Move para o schema do contexto o que ele herda e apaga o resto do legado, inclusive o histórico legado. Roda na
    /// transação da conversão.
    /// </summary>
    Task AssumirAsync(TContexto contexto, CancellationToken cancellationToken);
}

/// <summary>
/// Inscrição dos contextos nas migrations da inicialização da API (specs/024-remover-nucleo-antigo, research R8;
/// contracts/migracoes-na-inicializacao.md). A ordem das chamadas é a ordem de conversão e de <c>MigrateAsync</c>.
/// </summary>
public static class MigracoesRegistro
{
    /// <summary>
    /// Inscreve <typeparamref name="TContexto"/> nas migrations da inicialização (só a API chama). Na primeira chamada,
    /// registra o coordenador e as opções da seção <c>Persistencia</c>.
    /// </summary>
    /// <param name="historicoDaMain">
    /// Ids que identificam o contexto num banco na main anterior à spec 024: os do próprio histórico ou, com legado, os
    /// do histórico legado.
    /// </param>
    /// <param name="legado">Histórico fora do schema do contexto (só a mensageria).</param>
    public static IServiceCollection AddMigracoesNaInicializacao<TContexto>(
        this IServiceCollection servicos,
        IReadOnlyCollection<string> historicoDaMain,
        ILegadoDeMigracoes<TContexto>? legado = null)
        where TContexto : DbContext
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(historicoDaMain);

        servicos.AddOptions<OpcoesMigracoes>().BindConfiguration(OpcoesMigracoes.Secao);
        servicos.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, MigracoesNaInicializacao>());
        servicos.AddSingleton(new ContextoMigravel(
            typeof(TContexto),
            [.. historicoDaMain],
            legado is null ? null : new LegadoAdaptado<TContexto>(legado)));

        return servicos;
    }

    /// <summary>Legado tipado visto pelo coordenador como <see cref="DbContext"/>.</summary>
    private sealed class LegadoAdaptado<TContexto>(ILegadoDeMigracoes<TContexto> legado) : ILegadoDeMigracoes<DbContext>
        where TContexto : DbContext
    {
        public Task<IReadOnlyCollection<string>?> LerHistoricoAsync(DbContext contexto, CancellationToken cancellationToken) =>
            legado.LerHistoricoAsync((TContexto)contexto, cancellationToken);

        public Task AssumirAsync(DbContext contexto, CancellationToken cancellationToken) =>
            legado.AssumirAsync((TContexto)contexto, cancellationToken);
    }
}

/// <summary>Opções lidas pelo coordenador (mesma chave de antes da spec 024).</summary>
internal sealed class OpcoesMigracoes
{
    public const string Secao = "Persistencia";

    public bool AplicarMigracoesNaInicializacao { get; set; }
}

/// <summary>Um contexto inscrito nas migrations da inicialização.</summary>
internal sealed record ContextoMigravel(Type Tipo, IReadOnlyList<string> HistoricoDaMain, ILegadoDeMigracoes<DbContext>? Legado)
{
    public string Nome => Tipo.Name;
}
