using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.SharedKernel.Mensageria.Persistencia.Migrations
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
                name: "mensageria");

            migrationBuilder.CreateTable(
                name: "eventos_processados",
                schema: "mensageria",
                columns: table => new
                {
                    evento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome_consumidor = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    processado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_eventos_processados", x => new { x.evento_id, x.nome_consumidor });
                });

            migrationBuilder.CreateTable(
                name: "outbox_eventos",
                schema: "mensageria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    versao = table.Column<int>(type: "integer", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    ocorrido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    publicado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    trace_parent = table.Column<string>(type: "character varying(55)", maxLength: 55, nullable: true),
                    trace_state = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_eventos", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_eventos_pendentes",
                schema: "mensageria",
                table: "outbox_eventos",
                column: "ocorrido_em",
                filter: "publicado_em IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "eventos_processados",
                schema: "mensageria");

            migrationBuilder.DropTable(
                name: "outbox_eventos",
                schema: "mensageria");
        }
    }
}
