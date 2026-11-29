using Bank.Modulos.Transferencias.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Transferencias.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Leva os dados de Transferências para o schema transferencias (specs/020-modulo-transferencias, FR-018 a FR-021;
    /// research R11), sem cópia: a tabela com ALTER TABLE ... SET SCHEMA (linhas, índices, checks e o trigger vão junto)
    /// e o trigger de imutabilidade, agora com uma função de Transferências. A função de public continua, porque os
    /// triggers de Cartões a usam. O Down é explícito com newSchema public, como nas specs 018 e 019.
    /// </summary>
    internal partial class MoverParaSchemaTransferencias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "transferencias");

            migrationBuilder.RenameTable(
                name: "transferencias",
                newName: "transferencias",
                newSchema: "transferencias");

            migrationBuilder.Sql(SqlTransferencias.Ler("Procedures/ProtegerTransferencias.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlTransferencias.Ler("Procedures/RemoverProtecaoTransferencias.sql"));

            // Explícito: com newSchema nulo, o Npgsql só renomearia dentro de transferencias.
            migrationBuilder.RenameTable(
                name: "transferencias",
                schema: "transferencias",
                newName: "transferencias",
                newSchema: "public");
        }
    }
}
