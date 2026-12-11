using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bandeira.Api.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Pagamento de fatura com valor liberado zero, quando só quitou juros (specs/027-pagamento-parcial-estorno, FR-007; R11).
    /// </summary>
    internal partial class PagamentoFaturaValorZero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_pagamentos_fatura_valor",
                schema: "bandeira",
                table: "pagamentos_fatura");

            migrationBuilder.AddCheckConstraint(
                name: "ck_pagamentos_fatura_valor",
                schema: "bandeira",
                table: "pagamentos_fatura",
                sql: "valor_liberado >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_pagamentos_fatura_valor",
                schema: "bandeira",
                table: "pagamentos_fatura");

            migrationBuilder.AddCheckConstraint(
                name: "ck_pagamentos_fatura_valor",
                schema: "bandeira",
                table: "pagamentos_fatura",
                sql: "valor_liberado > 0");
        }
    }
}
