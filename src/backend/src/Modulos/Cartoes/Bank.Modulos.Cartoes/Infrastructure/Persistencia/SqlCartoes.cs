using Bank.SharedKernel.Infrastructure.Persistencia;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia;

/// <summary>
/// Arquivos <c>.sql</c> de Cartões (<c>Infrastructure/Persistencia/Sql</c>), que só tocam as tabelas de Cartões
/// (specs/021-modulo-cartoes, research R16, R17).
/// </summary>
internal static class SqlCartoes
{
    private static readonly LeitorSqlEmbutido Leitor =
        new(typeof(SqlCartoes).Assembly, "Bank.Modulos.Cartoes.Infrastructure.Persistencia.Sql.");

    public static string Ler(string caminho) => Leitor.Ler(caminho);

    public static IReadOnlyList<string> Disponiveis() => Leitor.Disponiveis();
}
