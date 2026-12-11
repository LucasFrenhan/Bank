using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1861 // código gerado: arrays constantes dos índices compostos

namespace Bank.Modulos.Contas.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Dívida da carteira e pagamentos de dívida, e os tipos de lançamento de estorno e quitação
    /// (specs/027-pagamento-parcial-estorno, data-model §3; research R9).
    /// </summary>
    internal partial class DividasCarteira : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_origem",
                schema: "contas",
                table: "lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_tipo",
                schema: "contas",
                table: "lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_tipo_origem",
                schema: "contas",
                table: "lancamentos");

            migrationBuilder.CreateTable(
                name: "dividas",
                schema: "contas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    carteira_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo_origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    origem_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor_original = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    valor_restante = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    quitada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dividas", x => x.id);
                    table.CheckConstraint("ck_dividas_quitada", "(valor_restante = 0) = (quitada_em IS NOT NULL)");
                    table.CheckConstraint("ck_dividas_tipo_origem", "tipo_origem IN ('Estorno')");
                    table.CheckConstraint("ck_dividas_valores", "valor_original > 0 AND valor_restante >= 0 AND valor_restante <= valor_original");
                    table.ForeignKey(
                        name: "fk_dividas_carteiras",
                        column: x => x.carteira_id,
                        principalSchema: "contas",
                        principalTable: "carteiras",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pagamentos_divida",
                schema: "contas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    divida_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    pago_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pagamentos_divida", x => x.id);
                    table.CheckConstraint("ck_pagamentos_divida_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_pagamentos_divida_dividas",
                        column: x => x.divida_id,
                        principalSchema: "contas",
                        principalTable: "dividas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_direcao_estorno",
                schema: "contas",
                table: "lancamentos",
                sql: "(tipo NOT IN ('EstornoCompra', 'QuitacaoDivida') OR direcao = 'Saida') AND (tipo <> 'DevolucaoEstorno' OR direcao = 'Entrada')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_origem",
                schema: "contas",
                table: "lancamentos",
                sql: "(tipo = 'Abertura') = (origem_id IS NULL) AND (tipo_origem IS NULL) = (origem_id IS NULL) AND (tipo = 'Transferencia') = (tipo_origem IS NOT DISTINCT FROM 'Transferencia') AND (tipo = 'PagamentoFatura') = (tipo_origem IS NOT DISTINCT FROM 'Fatura') AND (tipo IN ('LiquidacaoRecebivel', 'AntecipacaoRecebivel')) = (tipo_origem IS NOT DISTINCT FROM 'Recebivel') AND (tipo IN ('EstornoCompra', 'DevolucaoEstorno')) = (tipo_origem IS NOT DISTINCT FROM 'Estorno') AND (tipo = 'QuitacaoDivida') = (tipo_origem IS NOT DISTINCT FROM 'Divida')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_tipo",
                schema: "contas",
                table: "lancamentos",
                sql: "tipo IN ('Abertura', 'Transferencia', 'PagamentoFatura', 'LiquidacaoRecebivel', 'AntecipacaoRecebivel', 'EstornoCompra', 'DevolucaoEstorno', 'QuitacaoDivida')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_tipo_origem",
                schema: "contas",
                table: "lancamentos",
                sql: "tipo_origem IS NULL OR tipo_origem IN ('Transferencia', 'Fatura', 'Recebivel', 'Estorno', 'Divida')");

            migrationBuilder.CreateIndex(
                name: "ix_dividas_abertas",
                schema: "contas",
                table: "dividas",
                columns: new[] { "carteira_id", "criada_em" },
                filter: "quitada_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_dividas_origem",
                schema: "contas",
                table: "dividas",
                columns: new[] { "tipo_origem", "origem_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pagamentos_divida_divida_id",
                schema: "contas",
                table: "pagamentos_divida",
                column: "divida_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pagamentos_divida",
                schema: "contas");

            migrationBuilder.DropTable(
                name: "dividas",
                schema: "contas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_direcao_estorno",
                schema: "contas",
                table: "lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_origem",
                schema: "contas",
                table: "lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_tipo",
                schema: "contas",
                table: "lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_tipo_origem",
                schema: "contas",
                table: "lancamentos");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_origem",
                schema: "contas",
                table: "lancamentos",
                sql: "(tipo = 'Abertura') = (origem_id IS NULL) AND (tipo_origem IS NULL) = (origem_id IS NULL) AND (tipo = 'Transferencia') = (tipo_origem IS NOT DISTINCT FROM 'Transferencia') AND (tipo = 'PagamentoFatura') = (tipo_origem IS NOT DISTINCT FROM 'Fatura') AND (tipo IN ('LiquidacaoRecebivel', 'AntecipacaoRecebivel')) = (tipo_origem IS NOT DISTINCT FROM 'Recebivel')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_tipo",
                schema: "contas",
                table: "lancamentos",
                sql: "tipo IN ('Abertura', 'Transferencia', 'PagamentoFatura', 'LiquidacaoRecebivel', 'AntecipacaoRecebivel')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_tipo_origem",
                schema: "contas",
                table: "lancamentos",
                sql: "tipo_origem IS NULL OR tipo_origem IN ('Transferencia', 'Fatura', 'Recebivel')");
        }
    }
}
