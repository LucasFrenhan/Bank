using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Transferencias.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Estado do contexto gerado do modelo (specs/024-remover-nucleo-antigo, research R6): cria o schema e tudo o que é do
    /// contexto num banco vazio. Num banco na main anterior à spec 024, não roda: a conversão do coordenador só a registra no
    /// histórico (research R7).
    /// </summary>
    internal partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "transferencias");

            migrationBuilder.CreateTable(
                name: "transferencias",
                schema: "transferencias",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    chave_idempotencia = table.Column<Guid>(type: "uuid", nullable: false),
                    carteira_origem_id = table.Column<Guid>(type: "uuid", nullable: false),
                    carteira_destino_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transferencias", x => x.id);
                    table.CheckConstraint("ck_transferencias_origem_diferente_destino", "carteira_origem_id <> carteira_destino_id");
                    table.CheckConstraint("ck_transferencias_status", "status = 'Concluida'");
                    table.CheckConstraint("ck_transferencias_valor_positivo", "valor > 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_transferencias_carteira_destino_id",
                schema: "transferencias",
                table: "transferencias",
                column: "carteira_destino_id");

            migrationBuilder.CreateIndex(
                name: "ix_transferencias_origem_criado_em",
                schema: "transferencias",
                table: "transferencias",
                columns: new[] { "carteira_origem_id", "criado_em" });

            migrationBuilder.CreateIndex(
                name: "ux_transferencias_origem_chave",
                schema: "transferencias",
                table: "transferencias",
                columns: new[] { "carteira_origem_id", "chave_idempotencia" },
                unique: true);

            // Imutabilidade das transferências (specs/024-remover-nucleo-antigo, research R6).
            migrationBuilder.Sql(SqlTransferencias.Ler("Procedures/ProtegerTransferencias.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "transferencias",
                schema: "transferencias");

            migrationBuilder.Sql(SqlTransferencias.Ler("Procedures/RemoverFuncaoDeTransferencias.sql"));
        }
    }
}
