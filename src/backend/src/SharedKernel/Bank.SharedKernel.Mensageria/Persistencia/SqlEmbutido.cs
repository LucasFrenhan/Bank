using Bank.SharedKernel.Infrastructure.Persistencia;

namespace Bank.SharedKernel.Mensageria.Persistencia;

/// <summary>
/// Leitura dos arquivos <c>.sql</c> de <c>Persistencia/Sql</c> do bloco de mensageria, embutidos no assembly
/// (constituição v1.1.0: SQL puro nunca como string no C#). Caminhos relativos a <c>Persistencia/Sql</c>, por exemplo
/// <c>Consultas/BloquearCarteirasParaTransferencia.sql</c>. A leitura é a comum do Shared Kernel
/// (specs/018-modulo-identidade, research R12).
/// </summary>
internal static class SqlEmbutido
{
    private static readonly LeitorSqlEmbutido Leitor = new(typeof(SqlEmbutido).Assembly, "Bank.SharedKernel.Mensageria.Persistencia.Sql.");

    public static string Ler(string caminho) => Leitor.Ler(caminho);

    /// <summary>Caminhos de todos os arquivos embutidos (para verificação nos testes).</summary>
    public static IReadOnlyList<string> Disponiveis() => Leitor.Disponiveis();
}
