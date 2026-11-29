using Bank.SharedKernel.Infrastructure.Persistencia;

namespace Bank.Infrastructure.Persistencia;

/// <summary>
/// Leitura dos arquivos <c>.sql</c> de <c>Persistencia/Sql</c> do núcleo antigo, embutidos no assembly
/// (constituição v1.1.0: SQL puro nunca como string no C#). Caminhos relativos a <c>Persistencia/Sql</c>, por exemplo
/// <c>Consultas/BloquearCarteirasParaTransferencia.sql</c>. A leitura é a comum do Shared Kernel
/// (specs/018-modulo-identidade, research R12).
/// </summary>
public static class SqlEmbutido
{
    private static readonly LeitorSqlEmbutido Leitor = new(typeof(SqlEmbutido).Assembly, "Bank.Infrastructure.Persistencia.Sql.");

    public static string Ler(string caminho) => Leitor.Ler(caminho);

    /// <summary>Caminhos de todos os arquivos embutidos (para verificação nos testes).</summary>
    public static IReadOnlyList<string> Disponiveis() => Leitor.Disponiveis();
}
