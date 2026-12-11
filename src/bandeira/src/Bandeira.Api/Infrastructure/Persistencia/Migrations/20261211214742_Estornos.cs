using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1861 // código gerado: arrays constantes dos índices compostos

namespace Bandeira.Api.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Estornos, avisos de decisão e liberações de limite (specs/027-pagamento-parcial-estorno, data-model §4).
    /// </summary>
    internal partial class Estornos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "estornos",
                schema: "bandeira",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    autorizacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    emissor = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    origem = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    chave_idempotencia = table.Column<Guid>(type: "uuid", nullable: true),
                    valor = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    situacao = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decidido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_estornos", x => x.id);
                    table.CheckConstraint("ck_estornos_chave", "(origem = 'Emissor') = (chave_idempotencia IS NOT NULL)");
                    table.CheckConstraint("ck_estornos_decisao", "(situacao = 'Pendente' AND decidido_em IS NULL AND motivo IS NULL) OR (situacao = 'Aprovado' AND decidido_em IS NOT NULL AND motivo IS NULL) OR (situacao = 'Recusado' AND decidido_em IS NOT NULL AND motivo IS NOT NULL)");
                    table.CheckConstraint("ck_estornos_origem", "origem IN ('Emissor', 'Operador')");
                    table.CheckConstraint("ck_estornos_situacao", "situacao IN ('Pendente', 'Aprovado', 'Recusado')");
                    table.CheckConstraint("ck_estornos_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_estornos_autorizacao",
                        column: x => x.autorizacao_id,
                        principalSchema: "bandeira",
                        principalTable: "autorizacoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_estornos_cartao",
                        column: x => x.cartao_id,
                        principalSchema: "bandeira",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "liberacoes_limite",
                schema: "bandeira",
                columns: table => new
                {
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    liberacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    recebida_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_liberacoes_limite", x => new { x.cartao_id, x.liberacao_id });
                    table.CheckConstraint("ck_liberacoes_limite_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_liberacoes_limite_cartao",
                        column: x => x.cartao_id,
                        principalSchema: "bandeira",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "avisos_estorno",
                schema: "bandeira",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    estorno_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recebido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_avisos_estorno", x => x.id);
                    table.ForeignKey(
                        name: "fk_avisos_estorno_estorno",
                        column: x => x.estorno_id,
                        principalSchema: "bandeira",
                        principalTable: "estornos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_avisos_estorno_nao_recebidos",
                schema: "bandeira",
                table: "avisos_estorno",
                column: "criado_em",
                filter: "recebido_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_avisos_estorno_estorno_id",
                schema: "bandeira",
                table: "avisos_estorno",
                column: "estorno_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_estornos_cartao_id",
                schema: "bandeira",
                table: "estornos",
                column: "cartao_id");

            migrationBuilder.CreateIndex(
                name: "ix_estornos_pendentes",
                schema: "bandeira",
                table: "estornos",
                column: "criado_em",
                filter: "situacao = 'Pendente'");

            migrationBuilder.CreateIndex(
                name: "ux_estornos_autorizacao_ativo",
                schema: "bandeira",
                table: "estornos",
                column: "autorizacao_id",
                unique: true,
                filter: "situacao IN ('Pendente', 'Aprovado')");

            migrationBuilder.CreateIndex(
                name: "ux_estornos_emissor_chave",
                schema: "bandeira",
                table: "estornos",
                columns: new[] { "emissor", "chave_idempotencia" },
                unique: true,
                filter: "chave_idempotencia IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "avisos_estorno",
                schema: "bandeira");

            migrationBuilder.DropTable(
                name: "liberacoes_limite",
                schema: "bandeira");

            migrationBuilder.DropTable(
                name: "estornos",
                schema: "bandeira");
        }
    }
}
