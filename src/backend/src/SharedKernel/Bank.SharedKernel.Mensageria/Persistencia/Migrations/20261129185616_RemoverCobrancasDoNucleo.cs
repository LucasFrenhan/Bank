using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.SharedKernel.Mensageria.Persistencia.Migrations
{
    /// <summary>
    /// Tira Cobranças e Recebíveis do modelo do núcleo antigo (specs/022-modulo-cobrancas, FR-022; research R13). Editada
    /// à mão para ficar vazia, sem <c>DropTable</c>: as tabelas <c>cobrancas</c> e <c>recebiveis</c>, seus índices,
    /// restrições e a chave estrangeira interna <c>fk_recebiveis_cobrancas</c> continuam e passam a ser do módulo
    /// Cobranças (linha de base vazia e MoverParaSchemaCobrancas, migrations do módulo). Não há chave estrangeira entre
    /// contextos a remover.
    /// </summary>
    public partial class RemoverCobrancasDoNucleo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
