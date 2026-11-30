using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.SharedKernel.Mensageria.Persistencia.Migrations
{
    /// <summary>
    /// Tira a transferência do modelo do núcleo antigo (specs/020-modulo-transferencias, FR-019; research R11). Editada à
    /// mão, sem <c>DropTable</c>: a tabela <c>transferencias</c>, seus índices, restrições e o trigger de imutabilidade
    /// continuam e passam a ser do módulo Transferências (linha de base vazia e MoverParaSchemaTransferencias, migrations
    /// do módulo). Não há chave estrangeira a remover: as de carteira saíram na spec 019 e a de usuário, na spec 018.
    /// </summary>
    public partial class RemoverTransferenciasDoNucleo : Migration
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
