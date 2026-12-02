using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Migrations
{
    /// <summary>Motivos de recusa da bandeira externa no check da cobrança (specs/025-bandeira-externa, R9).</summary>
    internal partial class MotivosBandeiraExterna : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_cobrancas_recusa_motivo",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cobrancas_recusa_motivo",
                schema: "cobrancas",
                table: "cobrancas",
                sql: "ultima_recusa_motivo IN ('CartaoNaoAutorizado', 'FaturaVencida', 'LimiteInsuficiente', 'CartaoPendenteRegistro', 'ServicoPagamentoIndisponivel', 'CartaoBloqueado', 'RecusadaPelaBandeira')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_cobrancas_recusa_motivo",
                schema: "cobrancas",
                table: "cobrancas");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cobrancas_recusa_motivo",
                schema: "cobrancas",
                table: "cobrancas",
                sql: "ultima_recusa_motivo IN ('CartaoNaoAutorizado', 'FaturaVencida', 'LimiteInsuficiente')");
        }
    }
}
