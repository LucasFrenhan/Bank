using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Identidade.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Leva as tabelas de Identidade para o schema identidade com ALTER TABLE ... SET SCHEMA: linhas, índices, check
    /// constraints e as chaves internas (fk_sessoes_usuarios, fk_credenciais_renovacao_sessoes) vão junto, sem cópia
    /// (specs/018-modulo-identidade, FR-016, FR-017, research R11). Roda depois da migration do núcleo antigo que remove
    /// as chaves estrangeiras vindas de fora.
    /// </summary>
    internal partial class MoverParaSchemaIdentidade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "identidade");

            migrationBuilder.RenameTable(
                name: "usuarios",
                newName: "usuarios",
                newSchema: "identidade");

            migrationBuilder.RenameTable(
                name: "sessoes",
                newName: "sessoes",
                newSchema: "identidade");

            migrationBuilder.RenameTable(
                name: "credenciais_renovacao",
                newName: "credenciais_renovacao",
                newSchema: "identidade");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Explícito: com newSchema nulo, o Npgsql só renomearia dentro de identidade.
            migrationBuilder.RenameTable(
                name: "usuarios",
                schema: "identidade",
                newName: "usuarios",
                newSchema: "public");

            migrationBuilder.RenameTable(
                name: "sessoes",
                schema: "identidade",
                newName: "sessoes",
                newSchema: "public");

            migrationBuilder.RenameTable(
                name: "credenciais_renovacao",
                schema: "identidade",
                newName: "credenciais_renovacao",
                newSchema: "public");
        }
    }
}
