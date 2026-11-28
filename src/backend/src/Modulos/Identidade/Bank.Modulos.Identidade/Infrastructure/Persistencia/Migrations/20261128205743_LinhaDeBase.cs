using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Identidade.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Linha de base de Identidade (specs/018-modulo-identidade, FR-017, research R11): só registra o modelo no histórico
    /// do módulo. As tabelas usuarios, sessoes e credenciais_renovacao já existem, criadas pelas migrations do núcleo
    /// antigo (que sempre rodam antes); nada é criado nem apagado aqui.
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
