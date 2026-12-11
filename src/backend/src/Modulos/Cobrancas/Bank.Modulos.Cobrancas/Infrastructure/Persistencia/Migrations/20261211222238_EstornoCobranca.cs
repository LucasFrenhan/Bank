using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Efeito do estorno no cobrador e suspensão/cancelamento do recebível (specs/027-pagamento-parcial-estorno, data-model §2 e §3).
    /// </summary>
    internal partial class EstornoCobranca : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_recebiveis_devidos",
                schema: "cobrancas",
                table: "recebiveis");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recebiveis_situacao",
                schema: "cobrancas",
                table: "recebiveis");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recebiveis_situacao_coerente",
                schema: "cobrancas",
                table: "recebiveis");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "suspenso_em",
                schema: "cobrancas",
                table: "recebiveis",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "estornos_cobranca",
                schema: "cobrancas",
                columns: table => new
                {
                    estorno_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cobranca_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recebivel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    forma = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    origem_debito = table.Column<Guid>(type: "uuid", nullable: true),
                    origem_devolucao = table.Column<Guid>(type: "uuid", nullable: true),
                    origem_debito_tardio = table.Column<Guid>(type: "uuid", nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    concluido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_estornos_cobranca", x => x.estorno_id);
                    table.CheckConstraint("ck_estornos_cobranca_forma", "(forma = 'RecebivelSuspenso' AND origem_debito IS NULL AND origem_devolucao IS NULL) OR (forma = 'DebitoCarteira' AND origem_debito IS NOT NULL AND valor > 0)");
                    table.CheckConstraint("ck_estornos_cobranca_valor", "valor >= 0 AND (origem_debito_tardio IS NULL OR valor > 0)");
                    table.ForeignKey(
                        name: "fk_estornos_cobranca_cobrancas",
                        column: x => x.cobranca_id,
                        principalSchema: "cobrancas",
                        principalTable: "cobrancas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_estornos_cobranca_recebiveis",
                        column: x => x.recebivel_id,
                        principalSchema: "cobrancas",
                        principalTable: "recebiveis",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_recebiveis_devidos",
                schema: "cobrancas",
                table: "recebiveis",
                column: "data_prevista",
                filter: "situacao = 'Pendente' AND suspenso_em IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recebiveis_situacao",
                schema: "cobrancas",
                table: "recebiveis",
                sql: "situacao IN ('Pendente', 'Liquidado', 'Antecipado', 'Cancelado')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recebiveis_situacao_coerente",
                schema: "cobrancas",
                table: "recebiveis",
                sql: "(situacao IN ('Pendente', 'Cancelado')) = (recebido_em IS NULL) AND (situacao = 'Antecipado') = (chave_idempotencia IS NOT NULL) AND (situacao = 'Antecipado' OR taxa = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recebiveis_suspenso",
                schema: "cobrancas",
                table: "recebiveis",
                sql: "suspenso_em IS NULL OR situacao = 'Pendente'");

            migrationBuilder.CreateIndex(
                name: "ix_estornos_cobranca_cobranca_id",
                schema: "cobrancas",
                table: "estornos_cobranca",
                column: "cobranca_id");

            migrationBuilder.CreateIndex(
                name: "ix_estornos_cobranca_recebivel_id",
                schema: "cobrancas",
                table: "estornos_cobranca",
                column: "recebivel_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "estornos_cobranca",
                schema: "cobrancas");

            migrationBuilder.DropIndex(
                name: "ix_recebiveis_devidos",
                schema: "cobrancas",
                table: "recebiveis");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recebiveis_situacao",
                schema: "cobrancas",
                table: "recebiveis");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recebiveis_situacao_coerente",
                schema: "cobrancas",
                table: "recebiveis");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recebiveis_suspenso",
                schema: "cobrancas",
                table: "recebiveis");

            migrationBuilder.DropColumn(
                name: "suspenso_em",
                schema: "cobrancas",
                table: "recebiveis");

            migrationBuilder.CreateIndex(
                name: "ix_recebiveis_devidos",
                schema: "cobrancas",
                table: "recebiveis",
                column: "data_prevista",
                filter: "situacao = 'Pendente'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recebiveis_situacao",
                schema: "cobrancas",
                table: "recebiveis",
                sql: "situacao IN ('Pendente', 'Liquidado', 'Antecipado')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recebiveis_situacao_coerente",
                schema: "cobrancas",
                table: "recebiveis",
                sql: "(situacao = 'Pendente') = (recebido_em IS NULL) AND (situacao = 'Antecipado') = (chave_idempotencia IS NOT NULL) AND (situacao = 'Antecipado' OR taxa = 0)");
        }
    }
}
