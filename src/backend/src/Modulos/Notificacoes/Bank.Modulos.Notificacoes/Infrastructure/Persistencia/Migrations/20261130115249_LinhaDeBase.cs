using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Notificacoes.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Linha de base de Notificações (specs/023-modulo-notificacoes, research R12): só registra o modelo no histórico do
    /// módulo. A tabela <c>notificacoes_auditoria</c>, seus índices e restrições já existem, criados pelas migrations do
    /// núcleo antigo (que sempre rodam antes); nada é criado nem apagado aqui (FR-014).
    /// </summary>
    internal partial class LinhaDeBase : Migration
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
