using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Linha de base de Cartões (specs/021-modulo-cartoes, research R16): só registra o modelo no histórico do módulo. As
    /// seis tabelas, seus índices, restrições, chaves estrangeiras internas, as bandeiras semeadas e os triggers de
    /// imutabilidade já existem, criados pelas migrations do núcleo antigo (que sempre rodam antes); nada é criado nem
    /// apagado aqui.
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
