using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Leva os dados de Cobranças para o schema cobrancas (specs/022-modulo-cobrancas, FR-022 a FR-024; research R13), sem
    /// cópia: as duas tabelas com ALTER TABLE ... SET SCHEMA (linhas, índices, checks e a chave estrangeira interna
    /// fk_recebiveis_cobrancas vão junto). Sem trigger: cobranças e recebíveis não são imutáveis. O Down é explícito com
    /// newSchema public, como nas specs 018 a 021; o schema cobrancas fica, porque guarda o histórico de migrations do
    /// módulo.
    /// </summary>
    internal partial class MoverParaSchemaCobrancas : Migration
    {
        private static readonly string[] Tabelas = ["cobrancas", "recebiveis"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "cobrancas");

            foreach (var tabela in Tabelas)
            {
                migrationBuilder.RenameTable(
                    name: tabela,
                    newName: tabela,
                    newSchema: "cobrancas");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Explícito: com newSchema nulo, o Npgsql só renomearia dentro de cobrancas.
            foreach (var tabela in Tabelas)
            {
                migrationBuilder.RenameTable(
                    name: tabela,
                    schema: "cobrancas",
                    newName: tabela,
                    newSchema: "public");
            }
        }
    }
}
