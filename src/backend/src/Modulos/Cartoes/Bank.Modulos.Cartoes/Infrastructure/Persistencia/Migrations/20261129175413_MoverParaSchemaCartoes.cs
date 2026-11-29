using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Leva os dados de Cartões para o schema cartoes (specs/021-modulo-cartoes, FR-019 a FR-024; research R16), sem
    /// cópia: as seis tabelas com ALTER TABLE ... SET SCHEMA (linhas, índices, checks, chaves estrangeiras internas,
    /// bandeiras semeadas e triggers vão junto) e os triggers de imutabilidade, agora com uma função de Cartões. A função
    /// de public fica sem trigger: os Down das migrations antigas dependem dela. O Down é explícito com newSchema public,
    /// como nas specs 018 a 020; o schema cartoes fica, porque guarda o histórico de migrations do módulo.
    /// </summary>
    internal partial class MoverParaSchemaCartoes : Migration
    {
        private static readonly string[] Tabelas =
            ["bandeiras", "cartoes", "faturas", "autorizacoes_cartao", "compras_cartao", "lancamentos_fatura"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "cartoes");

            foreach (var tabela in Tabelas)
            {
                migrationBuilder.RenameTable(
                    name: tabela,
                    newName: tabela,
                    newSchema: "cartoes");
            }

            migrationBuilder.Sql(SqlCartoes.Ler("Procedures/ProtegerRegistrosDeCartao.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlCartoes.Ler("Procedures/RemoverProtecaoRegistrosDeCartao.sql"));

            // Explícito: com newSchema nulo, o Npgsql só renomearia dentro de cartoes.
            foreach (var tabela in Tabelas)
            {
                migrationBuilder.RenameTable(
                    name: tabela,
                    schema: "cartoes",
                    newName: tabela,
                    newSchema: "public");
            }
        }
    }
}
