using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// Prazo, recusa e expiração da cobrança direcionada (specs/030-cobrancas-recebidas, data-model §1; R1, R9), gerada e
    /// reordenada: as colunas, o prazo das direcionadas pendentes por <c>PreencherValidadeCobrancas.sql</c> e só então as
    /// restrições e o índice, para os dados antigos passarem. O <c>Down</c> converte as recusadas e expiradas em canceladas:
    /// perde a distinção e serve só para desenvolvimento.
    /// </summary>
    internal partial class CobrancasRecebidas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_cobrancas_status",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expirada_em",
                schema: "cobrancas",
                table: "cobrancas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "recusada_em",
                schema: "cobrancas",
                table: "cobrancas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "valida_ate",
                schema: "cobrancas",
                table: "cobrancas",
                type: "date",
                nullable: true);

            migrationBuilder.Sql(SqlCobrancas.Ler("Procedures/PreencherValidadeCobrancas.sql"));

            migrationBuilder.CreateIndex(
                name: "ix_cobrancas_a_expirar",
                schema: "cobrancas",
                table: "cobrancas",
                column: "valida_ate",
                filter: "status = 'Pendente' AND valida_ate IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cobrancas_expirada_coerente",
                schema: "cobrancas",
                table: "cobrancas",
                sql: "(status = 'Expirada') = (expirada_em IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cobrancas_recusada_coerente",
                schema: "cobrancas",
                table: "cobrancas",
                sql: "(status = 'Recusada') = (recusada_em IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cobrancas_status",
                schema: "cobrancas",
                table: "cobrancas",
                sql: "status IN ('Pendente', 'Paga', 'Cancelada', 'Recusada', 'Expirada')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cobrancas_validade",
                schema: "cobrancas",
                table: "cobrancas",
                sql: "CASE WHEN destinatario_usuario_id IS NULL THEN valida_ate IS NULL ELSE valida_ate IS NOT NULL OR status IN ('Paga', 'Cancelada') END");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_cobrancas_a_expirar",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cobrancas_expirada_coerente",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cobrancas_recusada_coerente",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cobrancas_status",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cobrancas_validade",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.Sql(SqlCobrancas.Ler("Procedures/ReverterCobrancasRecebidas.sql"));

            migrationBuilder.DropColumn(
                name: "expirada_em",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.DropColumn(
                name: "recusada_em",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.DropColumn(
                name: "valida_ate",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cobrancas_status",
                schema: "cobrancas",
                table: "cobrancas",
                sql: "status IN ('Pendente', 'Paga', 'Cancelada')");
        }
    }
}
