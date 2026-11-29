using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Remove as chaves estrangeiras de <c>autorizacoes_cartao</c> e <c>compras_cartao</c> para <c>cobrancas</c>
    /// (specs/021-modulo-cartoes, FR-022; research R3, R16): Cartões passa a guardar a cobrança como
    /// <c>ReferenciaCobranca</c>, sem chave estrangeira. Colunas e índices continuam.
    /// </summary>
    public partial class RemoverFksDeCartoesParaCobrancas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_autorizacoes_cartao_cobrancas",
                table: "autorizacoes_cartao");

            migrationBuilder.DropForeignKey(
                name: "fk_compras_cartao_cobrancas",
                table: "compras_cartao");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "fk_autorizacoes_cartao_cobrancas",
                table: "autorizacoes_cartao",
                column: "cobranca_id",
                principalTable: "cobrancas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_compras_cartao_cobrancas",
                table: "compras_cartao",
                column: "cobranca_id",
                principalTable: "cobrancas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
