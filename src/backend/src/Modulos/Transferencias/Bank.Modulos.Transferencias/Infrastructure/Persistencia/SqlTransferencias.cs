using Bank.SharedKernel.Infrastructure.Persistencia;

namespace Bank.Modulos.Transferencias.Infrastructure.Persistencia;

/// <summary>
/// Arquivos <c>.sql</c> de Transferências (<c>Infrastructure/Persistencia/Sql</c>), que só tocam a tabela de
/// transferências (specs/020-modulo-transferencias, research R11).
/// </summary>
internal static class SqlTransferencias
{
    private static readonly LeitorSqlEmbutido Leitor =
        new(typeof(SqlTransferencias).Assembly, "Bank.Modulos.Transferencias.Infrastructure.Persistencia.Sql.");

    public static string Ler(string caminho) => Leitor.Ler(caminho);

    public static IReadOnlyList<string> Disponiveis() => Leitor.Disponiveis();
}
