using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.SharedKernel.Mensageria.Persistencia.Migrations
{
    /// <summary>
    /// Remove as chaves estrangeiras do núcleo antigo para carteiras: transferências (origem e destino), cobranças e
    /// recebíveis (specs/019-modulo-contas, FR-021; research R13). Ficam as colunas e os índices. Editada à mão: carteiras,
    /// lançamentos, bancos, contas externas e a sequência dos números de conta saem do modelo do núcleo antigo, mas as
    /// tabelas continuam; passam a ser do módulo Contas (linha de base vazia e MoverParaSchemaContas, migrations do módulo).
    /// </summary>
    public partial class RemoverDependenciasDeContas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_cobrancas_carteiras",
                table: "cobrancas");

            migrationBuilder.DropForeignKey(
                name: "fk_recebiveis_carteiras",
                table: "recebiveis");

            migrationBuilder.DropForeignKey(
                name: "fk_transferencias_carteira_destino",
                table: "transferencias");

            migrationBuilder.DropForeignKey(
                name: "fk_transferencias_carteira_origem",
                table: "transferencias");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "fk_cobrancas_carteiras",
                table: "cobrancas",
                column: "carteira_destino_id",
                principalTable: "carteiras",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_recebiveis_carteiras",
                table: "recebiveis",
                column: "carteira_id",
                principalTable: "carteiras",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_transferencias_carteira_destino",
                table: "transferencias",
                column: "carteira_destino_id",
                principalTable: "carteiras",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_transferencias_carteira_origem",
                table: "transferencias",
                column: "carteira_origem_id",
                principalTable: "carteiras",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
