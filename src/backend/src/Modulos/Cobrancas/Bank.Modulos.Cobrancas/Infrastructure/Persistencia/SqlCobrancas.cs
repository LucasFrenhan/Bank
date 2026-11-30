using Bank.SharedKernel.Infrastructure.Persistencia;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia;

/// <summary>
/// Arquivos <c>.sql</c> de Cobranças (<c>Infrastructure/Persistencia/Sql</c>), que só tocam as tabelas de Cobranças
/// (specs/022-modulo-cobrancas, research R7).
/// </summary>
internal static class SqlCobrancas
{
    private static readonly LeitorSqlEmbutido Leitor =
        new(typeof(SqlCobrancas).Assembly, "Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Sql.");

    public static string Ler(string caminho) => Leitor.Ler(caminho);

    public static IReadOnlyList<string> Disponiveis() => Leitor.Disponiveis();
}
