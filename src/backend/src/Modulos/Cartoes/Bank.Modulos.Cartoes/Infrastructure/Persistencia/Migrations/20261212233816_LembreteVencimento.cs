using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// Lembrete de vencimento (specs/028-notificacoes-clientes, data-model §3; research R4): coluna
    /// <c>lembrete_vencimento_em</c> e o índice parcial das faturas com lembrete pendente. Sem preenchimento de dados.
    /// </summary>
    internal partial class LembreteVencimento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "lembrete_vencimento_em",
                schema: "cartoes",
                table: "faturas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_faturas_lembrete_pendente",
                schema: "cartoes",
                table: "faturas",
                column: "vencimento",
                filter: "liberada_em IS NOT NULL AND paga_em IS NULL AND lembrete_vencimento_em IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_faturas_lembrete_pendente",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropColumn(
                name: "lembrete_vencimento_em",
                schema: "cartoes",
                table: "faturas");
        }
    }
}
