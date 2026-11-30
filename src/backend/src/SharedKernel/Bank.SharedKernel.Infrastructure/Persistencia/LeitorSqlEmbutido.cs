using System.Collections.Concurrent;
using System.Reflection;

namespace Bank.SharedKernel.Infrastructure.Persistencia;

/// <summary>
/// Leitura dos arquivos <c>.sql</c> embutidos no assembly da Infrastructure de um contexto (constituição: SQL puro
/// nunca como string no C#, no <c>Persistencia/Sql</c> do dono dos dados; specs/018-modulo-identidade, research R12).
/// Caminhos relativos a <c>Persistencia/Sql</c>, por exemplo <c>Consultas/BloquearSessao.sql</c>.
/// </summary>
/// <param name="assembly">Assembly que embute os arquivos.</param>
/// <param name="prefixo">Prefixo dos recursos, por exemplo <c>Bank.SharedKernel.Mensageria.Persistencia.Sql.</c>.</param>
public sealed class LeitorSqlEmbutido(Assembly assembly, string prefixo)
{
    private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.Ordinal);

    public string Ler(string caminho)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminho);
        return _cache.GetOrAdd(caminho, Carregar);
    }

    /// <summary>Caminhos de todos os arquivos embutidos (para verificação nos testes).</summary>
    public IReadOnlyList<string> Disponiveis() =>
        [.. assembly.GetManifestResourceNames()
            .Where(nome => nome.StartsWith(prefixo, StringComparison.Ordinal) && nome.EndsWith(".sql", StringComparison.Ordinal))
            .Select(ParaCaminho)
            .Order(StringComparer.Ordinal)];

    private string Carregar(string caminho)
    {
        var recurso = prefixo + caminho.Replace('/', '.').Replace('\\', '.');
        using var fluxo = assembly.GetManifestResourceStream(recurso)
            ?? throw new InvalidOperationException($"Arquivo SQL não encontrado entre os recursos embutidos: {caminho}");
        using var leitor = new StreamReader(fluxo);
        return leitor.ReadToEnd();
    }

    private string ParaCaminho(string recurso)
    {
        var relativo = recurso[prefixo.Length..^".sql".Length];
        var ponto = relativo.IndexOf('.', StringComparison.Ordinal);
        return ponto < 0 ? relativo + ".sql" : $"{relativo[..ponto]}/{relativo[(ponto + 1)..]}.sql";
    }
}
