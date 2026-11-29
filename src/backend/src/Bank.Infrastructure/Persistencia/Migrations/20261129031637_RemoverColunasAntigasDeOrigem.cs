using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Fase 4 da origem do lançamento, contrair (specs/019-modulo-contas, US4; RN-03 da issue #63; research R2): remove
    /// as chaves estrangeiras de lancamentos para transferências, faturas e recebíveis, os índices antigos e as colunas
    /// transferencia_id, fatura_id e recebivel_id. A origem já está validada pelas restrições criadas na fase 3. O Down
    /// recria as colunas preenchidas a partir da origem, os índices e as chaves.
    /// </summary>
    public partial class RemoverColunasAntigasDeOrigem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_lancamentos_faturas",
                table: "lancamentos");

            migrationBuilder.DropForeignKey(
                name: "fk_lancamentos_recebiveis",
                table: "lancamentos");

            migrationBuilder.DropForeignKey(
                name: "fk_lancamentos_transferencias",
                table: "lancamentos");

            migrationBuilder.DropIndex(
                name: "ix_lancamentos_transferencia_id",
                table: "lancamentos");

            migrationBuilder.DropIndex(
                name: "ux_lancamentos_fatura_id",
                table: "lancamentos");

            migrationBuilder.DropIndex(
                name: "ux_lancamentos_recebivel_id",
                table: "lancamentos");

            migrationBuilder.DropColumn(
                name: "fatura_id",
                table: "lancamentos");

            migrationBuilder.DropColumn(
                name: "recebivel_id",
                table: "lancamentos");

            migrationBuilder.DropColumn(
                name: "transferencia_id",
                table: "lancamentos");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "fatura_id",
                table: "lancamentos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "recebivel_id",
                table: "lancamentos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "transferencia_id",
                table: "lancamentos",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(SqlEmbutido.Ler("Migracoes/PreencherColunasAntigasDeOrigem.sql"));

            migrationBuilder.CreateIndex(
                name: "ix_lancamentos_transferencia_id",
                table: "lancamentos",
                column: "transferencia_id");

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_fatura_id",
                table: "lancamentos",
                column: "fatura_id",
                unique: true,
                filter: "fatura_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_recebivel_id",
                table: "lancamentos",
                column: "recebivel_id",
                unique: true,
                filter: "recebivel_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_lancamentos_faturas",
                table: "lancamentos",
                column: "fatura_id",
                principalTable: "faturas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lancamentos_recebiveis",
                table: "lancamentos",
                column: "recebivel_id",
                principalTable: "recebiveis",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lancamentos_transferencias",
                table: "lancamentos",
                column: "transferencia_id",
                principalTable: "transferencias",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
