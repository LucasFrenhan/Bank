using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Tira Cartões do modelo do núcleo antigo (specs/021-modulo-cartoes, FR-022; research R16). Editada à mão, sem
    /// <c>DropTable</c> nem <c>DeleteData</c>: as tabelas <c>bandeiras</c>, <c>cartoes</c>, <c>autorizacoes_cartao</c>,
    /// <c>compras_cartao</c>, <c>faturas</c> e <c>lancamentos_fatura</c>, seus índices, restrições, chaves estrangeiras
    /// internas e triggers continuam e passam a ser do módulo Cartões (linha de base vazia e MoverParaSchemaCartoes,
    /// migrations do módulo). Só a chave estrangeira de <c>cobrancas</c> para <c>bandeiras</c> sai; as de autorizações e
    /// compras para cobranças saíram em RemoverFksDeCartoesParaCobrancas.
    /// </summary>
    public partial class RemoverCartoesDoNucleo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_cobrancas_bandeiras",
                table: "cobrancas");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "fk_cobrancas_bandeiras",
                table: "cobrancas",
                column: "codigo_bandeira",
                principalTable: "bandeiras",
                principalColumn: "codigo",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
