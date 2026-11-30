using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.SharedKernel.Mensageria.Persistencia.Migrations
{
    /// <summary>
    /// Tira as notificações de auditoria do modelo do núcleo antigo (specs/023-modulo-notificacoes, FR-013; research R12).
    /// Editada à mão para ficar vazia, sem <c>DropTable</c>: a tabela <c>notificacoes_auditoria</c>, seus índices e
    /// restrições continuam e passam a ser do módulo Notificações (linha de base vazia e MoverParaSchemaNotificacoes,
    /// migrations do módulo). Não há chave estrangeira entre contextos a remover.
    /// </summary>
    public partial class RemoverNotificacoesDoNucleo : Migration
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
