using Bank.SharedKernel.Infrastructure.Persistencia;

namespace Bank.Modulos.Identidade.Infrastructure.Persistencia;

/// <summary>
/// Arquivos <c>.sql</c> de Identidade (<c>Infrastructure/Persistencia/Sql</c>), que só tocam o schema
/// <c>identidade</c> (specs/018-modulo-identidade, research R12).
/// </summary>
internal static class SqlIdentidade
{
    private static readonly LeitorSqlEmbutido Leitor =
        new(typeof(SqlIdentidade).Assembly, "Bank.Modulos.Identidade.Infrastructure.Persistencia.Sql.");

    public static string Ler(string caminho) => Leitor.Ler(caminho);

    public static IReadOnlyList<string> Disponiveis() => Leitor.Disponiveis();
}
