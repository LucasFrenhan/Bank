using Bank.SharedKernel.Infrastructure.Persistencia;

namespace Bank.Modulos.Contas.Infrastructure.Persistencia;

/// <summary>
/// Arquivos <c>.sql</c> de Contas (<c>Infrastructure/Persistencia/Sql</c>), que só tocam as tabelas de Contas
/// (specs/019-modulo-contas, research R14).
/// </summary>
internal static class SqlContas
{
    private static readonly LeitorSqlEmbutido Leitor =
        new(typeof(SqlContas).Assembly, "Bank.Modulos.Contas.Infrastructure.Persistencia.Sql.");

    public static string Ler(string caminho) => Leitor.Ler(caminho);

    public static IReadOnlyList<string> Disponiveis() => Leitor.Disponiveis();
}
