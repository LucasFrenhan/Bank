using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Contas.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Linha de base de Contas (specs/019-modulo-contas, FR-020, research R13): só registra o modelo no histórico do
    /// módulo. As tabelas carteiras, lancamentos, bancos e contas_externas e a sequência seq_numero_conta_one_bank já
    /// existem, criadas pelas migrations do núcleo antigo (que sempre rodam antes); nada é criado nem apagado aqui.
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
