using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Notificacoes.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Leva as notificações de auditoria para o schema notificacoes (specs/023-modulo-notificacoes, FR-013 a FR-015;
    /// research R12), sem cópia: ALTER TABLE ... SET SCHEMA (linhas, chave primária, índices e checks vão junto). Sem
    /// trigger. O Down é explícito com newSchema public, como nas specs 018 a 022; o schema notificacoes fica, porque
    /// guarda o histórico de migrations do módulo.
    /// </summary>
    internal partial class MoverParaSchemaNotificacoes : Migration
    {
        private const string Tabela = "notificacoes_auditoria";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "notificacoes");

            migrationBuilder.RenameTable(
                name: Tabela,
                newName: Tabela,
                newSchema: "notificacoes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Explícito: com newSchema nulo, o Npgsql só renomearia dentro de notificacoes.
            migrationBuilder.RenameTable(
                name: Tabela,
                schema: "notificacoes",
                newName: Tabela,
                newSchema: "public");
        }
    }
}
