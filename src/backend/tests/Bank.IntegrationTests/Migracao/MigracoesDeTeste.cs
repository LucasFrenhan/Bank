using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Bank.Api.Modulos;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Bank.SharedKernel.Mensageria;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Bank.IntegrationTests.Migracao;

/// <summary>
/// Migrations da inicialização fora da API, e leitura do banco para as comparações (specs/024-remover-nucleo-antigo,
/// FR-020a; research R9). Não usa o <see cref="BankApiFactory"/>: evita JWT e RabbitMQ e deixa a exceção do
/// coordenador sair direto para o teste.
/// </summary>
internal static partial class MigracoesDeTeste
{
    /// <summary>Schemas da aplicação depois da spec 024, mais o <c>public</c>.</summary>
    public static readonly string[] Schemas =
        ["identidade", "contas", "transferencias", "cartoes", "cobrancas", "notificacoes", "mensageria", "public"];

    /// <summary>Schemas dos seis módulos (dados de negócio).</summary>
    public static readonly string[] SchemasDosModulos =
        ["identidade", "contas", "transferencias", "cartoes", "cobrancas", "notificacoes"];

    /// <summary>
    /// Registra a persistência e as migrations como a API (mensageria e depois os módulos, na ordem de
    /// <see cref="RegistroModulos"/>) e executa só o coordenador de migrations da inicialização.
    /// </summary>
    public static async Task MigrarAsync(string connectionString, CancellationToken cancellationToken)
    {
        var configuracao = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Bank"] = connectionString,
                ["Persistencia:AplicarMigracoesNaInicializacao"] = "true",
                ["Jwt:ChaveAssinatura"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
                ["Cartoes:ChaveDerivacao"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
            })
            .Build();

        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSingleton<IConfiguration>(configuracao);
        servicos.AddMensageria(configuracao).AddMensageriaApi(configuracao);
        servicos.AddModulos(configuracao);

        await using var provedor = servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var coordenador = provedor.GetServices<IHostedService>().OfType<MigracoesNaInicializacao>().Single();
        await coordenador.StartAsync(cancellationToken);
    }

    /// <summary>Cria o banco vazio da connection string (o coordenador não cria bancos que já precisam existir).</summary>
    public static async Task CriarBancoAsync(string connectionString, CancellationToken cancellationToken)
    {
        var alvo = new NpgsqlConnectionStringBuilder(connectionString);
        var mestre = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres", Pooling = false };
        await using var conexao = new NpgsqlConnection(mestre.ConnectionString);
        await conexao.OpenAsync(cancellationToken);
        await using var comando = new NpgsqlCommand($"CREATE DATABASE \"{alvo.Database}\"", conexao);
        await comando.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Cria o banco e aplica o script congelado da main anterior à spec 024 (research R9).</summary>
    public static async Task AplicarBancoNaMainAsync(string connectionString, CancellationToken cancellationToken)
    {
        await CriarBancoAsync(connectionString, cancellationToken);
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Migracao", "BancoNaMain.sql"), cancellationToken);
        await ExecutarAsync(connectionString, script, cancellationToken);
    }

    public static async Task ExecutarAsync(string connectionString, string sql, CancellationToken cancellationToken)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync(cancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexao);
        await comando.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<List<string>> ListarAsync(string connectionString, string sql, CancellationToken cancellationToken)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync(cancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexao);
        if (sql.Contains("@schemas", StringComparison.Ordinal))
        {
            comando.Parameters.AddWithValue("schemas", Schemas);
        }

        await using var leitor = await comando.ExecuteReaderAsync(cancellationToken);
        var linhas = new List<string>();
        while (await leitor.ReadAsync(cancellationToken))
        {
            linhas.Add(leitor.IsDBNull(0) ? "<null>" : leitor.GetValue(0).ToString()!);
        }

        return linhas;
    }

    public static async Task<T> EscalarAsync<T>(string connectionString, string sql, CancellationToken cancellationToken)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync(cancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexao);
        return (T)(await comando.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>Linhas de cada tabela dos schemas dados (exceto históricos), serializadas e ordenadas.</summary>
    public static async Task<SortedDictionary<string, List<string>>> FotografarLinhasAsync(
        string connectionString, IEnumerable<string> tabelas, CancellationToken cancellationToken)
    {
        var fotografia = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var tabela in tabelas)
        {
            fotografia[tabela] = await ListarAsync(
                connectionString, $"SELECT row_to_json(t)::text FROM {tabela} t ORDER BY 1", cancellationToken);
        }

        return fotografia;
    }

    /// <summary>Tabelas (schema.tabela) dos schemas dados, sem os históricos de migrations.</summary>
    public static async Task<List<string>> TabelasAsync(string connectionString, IEnumerable<string> schemas, CancellationToken cancellationToken)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync(cancellationToken);
        await using var comando = new NpgsqlCommand(
            """
            SELECT schemaname || '.' || tablename FROM pg_tables
            WHERE schemaname = ANY(@schemas) AND tablename <> '__EFMigrationsHistory'
            ORDER BY 1
            """, conexao);
        comando.Parameters.AddWithValue("schemas", schemas.ToArray());
        await using var leitor = await comando.ExecuteReaderAsync(cancellationToken);
        var tabelas = new List<string>();
        while (await leitor.ReadAsync(cancellationToken))
        {
            tabelas.Add(leitor.GetString(0));
        }

        return tabelas;
    }

    /// <summary>
    /// Estrutura normalizada dos sete schemas e do <c>public</c> (FR-013, SC-004): tabelas, colunas (nome, tipo,
    /// nulidade e padrão), índices, restrições, sequências, funções, triggers, históricos de migrations e o conteúdo das
    /// tabelas semeadas. A ordem das colunas não conta.
    /// </summary>
    public static async Task<SortedSet<string>> EstruturaAsync(string connectionString, CancellationToken cancellationToken)
    {
        string[] consultas =
        [
            """
            SELECT 'tabela ' || n.nspname || '.' || c.relname
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = ANY(@schemas) AND c.relkind IN ('r', 'p', 'v', 'm')
            """,
            """
            SELECT 'coluna ' || n.nspname || '.' || c.relname || '.' || a.attname || ' ' || format_type(a.atttypid, a.atttypmod)
                   || CASE WHEN a.attnotnull THEN ' not null' ELSE ' null' END
                   || coalesce(' default ' || pg_get_expr(d.adbin, d.adrelid), '')
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
            WHERE n.nspname = ANY(@schemas) AND c.relkind = 'r' AND a.attnum > 0 AND NOT a.attisdropped
            """,
            """
            SELECT 'indice ' || pg_get_indexdef(i.indexrelid)
            FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = ANY(@schemas)
            """,
            """
            SELECT 'restricao ' || n.nspname || '.' || c.relname || ' ' || r.conname || ' ' || pg_get_constraintdef(r.oid)
            FROM pg_constraint r JOIN pg_class c ON c.oid = r.conrelid JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = ANY(@schemas)
            """,
            """
            SELECT 'sequencia ' || schemaname || '.' || sequencename || ' ' || data_type::text || ' ' || start_value
                   || ' ' || increment_by || ' ' || min_value || ' ' || max_value || ' ' || cycle
            FROM pg_sequences WHERE schemaname = ANY(@schemas)
            """,
            """
            SELECT 'funcao ' || pg_get_functiondef(p.oid)
            FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE n.nspname = ANY(@schemas)
              AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid = p.oid AND d.deptype = 'e')
            """,
            """
            SELECT 'trigger ' || pg_get_triggerdef(t.oid)
            FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = ANY(@schemas) AND NOT t.tgisinternal
            """,
            "SELECT 'banco ' || codigo || ' ' || nome FROM contas.bancos",
            "SELECT 'bandeira ' || codigo || ' ' || nome FROM cartoes.bandeiras",
        ];

        var estrutura = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var consulta in consultas)
        {
            foreach (var linha in await ListarAsync(connectionString, consulta, cancellationToken))
            {
                estrutura.Add(Normalizar(linha));
            }
        }

        foreach (var schema in Schemas)
        {
            foreach (var linha in await HistoricoAsync(connectionString, schema, cancellationToken))
            {
                estrutura.Add($"historico {schema} {linha}");
            }
        }

        return estrutura;
    }

    /// <summary>Linhas do histórico de migrations do schema (vazio se ele não existir).</summary>
    public static async Task<List<string>> HistoricoAsync(string connectionString, string schema, CancellationToken cancellationToken)
    {
        var existe = await EscalarAsync<bool>(
            connectionString, $"SELECT to_regclass('{schema}.\"__EFMigrationsHistory\"') IS NOT NULL", cancellationToken);
        return existe
            ? await ListarAsync(
                connectionString,
                $"SELECT \"MigrationId\" || ' ' || \"ProductVersion\" FROM {schema}.\"__EFMigrationsHistory\" ORDER BY 1",
                cancellationToken)
            : [];
    }

    /// <summary>
    /// Objetos de aplicação no <c>public</c> (SC-005): tabelas, sequências, visões e funções, sem os de extensões.
    /// </summary>
    public static Task<List<string>> ObjetosNoPublicAsync(string connectionString, CancellationToken cancellationToken) =>
        ListarAsync(
            connectionString,
            """
            SELECT c.relkind::text || ' ' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'S', 'v', 'm')
              AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid = c.oid AND d.deptype = 'e')
            UNION ALL
            SELECT 'f ' || p.proname FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE n.nspname = 'public'
              AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid = p.oid AND d.deptype = 'e')
            ORDER BY 1
            """,
            cancellationToken);

    /// <summary>
    /// O PostgreSQL reescreve <c>IN (…)</c> de forma equivalente quando o banco vem de um dump
    /// (<c>ANY ((ARRAY['a'::character varying, …])::text[])</c> vira <c>ANY (ARRAY[('a'::character varying)::text, …])</c>;
    /// cabeçalho de BancoNaMain.sql). A comparação usa a segunda forma.
    /// </summary>
    internal static string Normalizar(string linha) =>
        ListaDeTexto().Replace(linha, m =>
        {
            var itens = m.Groups["itens"].Value.Split(", ").Select(item => $"({item})::text");
            return $"ANY (ARRAY[{string.Join(", ", itens)}])";
        });

    [GeneratedRegex(@"ANY \(\(ARRAY\[(?<itens>[^\]]*)\]\)::text\[\]\)")]
    private static partial Regex ListaDeTexto();
}
