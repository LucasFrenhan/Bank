using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Linha de base de Cobranças (specs/022-modulo-cobrancas, research R13): só registra o modelo no histórico do
    /// módulo. As tabelas <c>cobrancas</c> e <c>recebiveis</c>, seus índices, restrições e a chave estrangeira interna já
    /// existem, criados pelas migrations do núcleo antigo (que sempre rodam antes); nada é criado nem apagado aqui.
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
