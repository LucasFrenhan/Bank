using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.SharedKernel.Infrastructure.Persistencia;

/// <summary>
/// Coordenador único das migrations na inicialização da API (specs/024-remover-nucleo-antigo, research R7 e R8;
/// contracts/migracoes-na-inicializacao.md). Classifica todos os contextos inscritos antes de mudar qualquer coisa;
/// num banco na main anterior à spec 024, converte os históricos numa única transação; depois aplica as migrations de
/// cada contexto, na ordem de registro. Não executa SQL escrito à mão: o SQL de histórico vem do
/// <see cref="IHistoryRepository"/> do EF, e o do <c>public</c> herdado fica no legado da mensageria.
/// </summary>
internal sealed class MigracoesNaInicializacao(
    IServiceScopeFactory scopeFactory,
    IEnumerable<ContextoMigravel> contextos,
    IOptions<OpcoesMigracoes> opcoes) : IHostedService
{
    internal enum Estado
    {
        Vazio,
        NaMain,
        Atual,
        Desatualizado,
    }

    private readonly ContextoMigravel[] _contextos = [.. contextos];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!opcoes.Value.AplicarMigracoesNaInicializacao || _contextos.Length == 0)
        {
            return;
        }

        await ConverterSeNecessarioAsync(cancellationToken);

        foreach (var inscrito in _contextos)
        {
            await using var escopo = scopeFactory.CreateAsyncScope();
            var contexto = (DbContext)escopo.ServiceProvider.GetRequiredService(inscrito.Tipo);
            await contexto.Database.MigrateAsync(cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Passos 1 a 5 do contrato: classificação e consistência de todos os contextos, e só então a conversão, numa
    /// transação. A classificação, que só lê, roda antes da transação: no EF 10, a verificação do histórico consulta a
    /// tabela e trata o "não existe" como resposta, e esse erro abortaria uma transação do PostgreSQL.
    /// </summary>
    private async Task ConverterSeNecessarioAsync(CancellationToken cancellationToken)
    {
        await using var escopo = scopeFactory.CreateAsyncScope();
        var resolvidos = _contextos
            .Select(inscrito => (Inscrito: inscrito, Contexto: (DbContext)escopo.ServiceProvider.GetRequiredService(inscrito.Tipo)))
            .ToArray();

        // Banco inexistente: todos Vazio; o MigrateAsync do primeiro contexto cria o banco.
        if (!await resolvidos[0].Contexto.GetService<IRelationalDatabaseCreator>().ExistsAsync(cancellationToken))
        {
            return;
        }

        var classificados = new List<(ContextoMigravel Inscrito, DbContext Contexto, Estado Estado, IReadOnlyCollection<string> Aplicadas)>();
        foreach (var (inscrito, contexto) in resolvidos)
        {
            var (estado, aplicadas) = await ClassificarAsync(inscrito, contexto, cancellationToken);
            classificados.Add((inscrito, contexto, estado, aplicadas));
        }

        var todosVazios = classificados.All(c => c.Estado == Estado.Vazio);
        var existente = classificados.All(c => c.Estado is Estado.Atual or Estado.NaMain);
        if (!todosVazios && !existente)
        {
            throw new InvalidOperationException(
                "Não foi possível migrar o banco: o banco precisa estar vazio ou na main imediatamente anterior à spec 024 " +
                "(specs/024-remover-nucleo-antigo). Nada foi alterado." + Environment.NewLine +
                string.Join(Environment.NewLine, classificados.Select(c =>
                    $"{c.Inscrito.Nome}: {c.Estado} (aplicadas: {Listar(c.Aplicadas)}; esperadas: {Listar(Esperadas(c.Inscrito, c.Contexto, c.Estado))})")));
        }

        var naMain = classificados.Where(c => c.Estado == Estado.NaMain).ToArray();
        if (naMain.Length == 0)
        {
            return;
        }

        var conexao = resolvidos[0].Contexto.Database.GetDbConnection();
        await conexao.OpenAsync(cancellationToken);
        try
        {
            await using var transacao = await conexao.BeginTransactionAsync(cancellationToken);
            foreach (var (_, contexto) in resolvidos)
            {
                await contexto.Database.UseTransactionAsync(transacao, cancellationToken);
            }

            foreach (var (inscrito, contexto, _, aplicadas) in naMain)
            {
                await ConverterAsync(inscrito, contexto, aplicadas, cancellationToken);
            }

            await transacao.CommitAsync(cancellationToken);

            foreach (var (_, contexto) in resolvidos)
            {
                await contexto.Database.UseTransactionAsync(null, cancellationToken);
            }
        }
        finally
        {
            await conexao.CloseAsync();
        }
    }

    private static async Task<(Estado Estado, IReadOnlyCollection<string> Aplicadas)> ClassificarAsync(
        ContextoMigravel inscrito, DbContext contexto, CancellationToken cancellationToken)
    {
        var historico = contexto.GetService<IHistoryRepository>();
        if (await historico.ExistsAsync(cancellationToken))
        {
            var aplicadas = (await historico.GetAppliedMigrationsAsync(cancellationToken)).Select(h => h.MigrationId).ToArray();
            if (aplicadas.Length > 0)
            {
                var doAssembly = contexto.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
                if (aplicadas.All(doAssembly.Contains))
                {
                    return (Estado.Atual, aplicadas);
                }

                return (inscrito.Legado is null && Iguais(aplicadas, inscrito.HistoricoDaMain) ? Estado.NaMain : Estado.Desatualizado, aplicadas);
            }
        }

        if (inscrito.Legado is null)
        {
            return (Estado.Vazio, []);
        }

        var legadas = await inscrito.Legado.LerHistoricoAsync(contexto, cancellationToken);
        if (legadas is null)
        {
            return (Estado.Vazio, []);
        }

        return (Iguais(legadas, inscrito.HistoricoDaMain) ? Estado.NaMain : Estado.Desatualizado, legadas);
    }

    /// <summary>
    /// Leva um contexto na main ao estado "todas as migrations do assembly aplicadas" sem recriar nada: assume o legado,
    /// garante o histórico próprio, apaga as linhas antigas e insere só a linha de base do assembly (a <c>Inicial</c>); as
    /// migrations seguintes rodam no <c>MigrateAsync</c> (specs/025-bandeira-externa).
    /// </summary>
    private static async Task ConverterAsync(
        ContextoMigravel inscrito, DbContext contexto, IReadOnlyCollection<string> aplicadas, CancellationToken cancellationToken)
    {
        if (inscrito.Legado is not null)
        {
            await inscrito.Legado.AssumirAsync(contexto, cancellationToken);
        }

        var historico = contexto.GetService<IHistoryRepository>();
        await contexto.Database.ExecuteSqlRawAsync(historico.GetCreateIfNotExistsScript(), cancellationToken);

        if (inscrito.Legado is null)
        {
            foreach (var antiga in aplicadas)
            {
                await contexto.Database.ExecuteSqlRawAsync(historico.GetDeleteScript(antiga), cancellationToken);
            }
        }

        // Só a linha de base (Inicial): as migrations posteriores (como a BandeiraExterna de Cartões, spec 025) ainda
        // precisam rodar, e o MigrateAsync seguinte as aplica.
        foreach (var migracao in contexto.Database.GetMigrations().Take(1))
        {
            await contexto.Database.ExecuteSqlRawAsync(
                historico.GetInsertScript(new HistoryRow(migracao, ProductInfo.GetVersion())), cancellationToken);
        }
    }

    private static IReadOnlyCollection<string> Esperadas(ContextoMigravel inscrito, DbContext contexto, Estado estado) =>
        estado == Estado.Atual ? [.. contexto.Database.GetMigrations()] : inscrito.HistoricoDaMain;

    private static bool Iguais(IEnumerable<string> a, IEnumerable<string> b) =>
        a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal), StringComparer.Ordinal);

    private static string Listar(IEnumerable<string> ids) => ids.Any() ? string.Join(", ", ids) : "nenhuma";
}
