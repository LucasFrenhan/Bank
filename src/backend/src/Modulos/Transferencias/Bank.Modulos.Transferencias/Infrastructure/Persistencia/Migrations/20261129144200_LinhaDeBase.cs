using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Transferencias.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Linha de base de Transferências (specs/020-modulo-transferencias, FR-019, research R11): só registra o modelo no
    /// histórico do módulo. A tabela transferencias, seus índices, restrições e o trigger de imutabilidade já existem,
    /// criados pelas migrations do núcleo antigo (que sempre rodam antes); nada é criado nem apagado aqui.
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
