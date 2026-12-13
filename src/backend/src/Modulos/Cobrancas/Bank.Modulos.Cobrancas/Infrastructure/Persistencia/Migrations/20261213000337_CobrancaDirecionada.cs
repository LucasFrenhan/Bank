using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// Cobrança direcionada (specs/028-notificacoes-clientes, data-model §2; research R5): coluna
    /// <c>destinatario_usuario_id</c>, índice parcial das recebidas e as recusas locais <c>SemCartao</c> e
    /// <c>CartaoVencido</c> na restrição do motivo. Sem preenchimento de dados: as cobranças existentes são por link.
    /// </summary>
    internal partial class CobrancaDirecionada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_cobrancas_recusa_motivo",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.AddColumn<Guid>(
                name: "destinatario_usuario_id",
                schema: "cobrancas",
                table: "cobrancas",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_cobrancas_destinatario",
                schema: "cobrancas",
                table: "cobrancas",
                columns: new[] { "destinatario_usuario_id", "criado_em" },
                descending: new[] { false, true },
                filter: "destinatario_usuario_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cobrancas_recusa_motivo",
                schema: "cobrancas",
                table: "cobrancas",
                sql: "ultima_recusa_motivo IN ('CartaoNaoAutorizado', 'FaturaVencida', 'LimiteInsuficiente', 'CartaoPendenteRegistro', 'ServicoPagamentoIndisponivel', 'CartaoBloqueado', 'RecusadaPelaBandeira', 'SemCartao', 'CartaoVencido')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_cobrancas_destinatario",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cobrancas_recusa_motivo",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.DropColumn(
                name: "destinatario_usuario_id",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cobrancas_recusa_motivo",
                schema: "cobrancas",
                table: "cobrancas",
                sql: "ultima_recusa_motivo IN ('CartaoNaoAutorizado', 'FaturaVencida', 'LimiteInsuficiente', 'CartaoPendenteRegistro', 'ServicoPagamentoIndisponivel', 'CartaoBloqueado', 'RecusadaPelaBandeira')");
        }
    }
}
