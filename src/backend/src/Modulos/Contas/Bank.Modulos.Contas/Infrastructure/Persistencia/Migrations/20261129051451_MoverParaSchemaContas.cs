using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Contas.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Leva os dados de Contas para o schema contas (specs/019-modulo-contas, FR-019, FR-020; research R13), sem cópia:
    /// <list type="bullet">
    /// <item>tabelas com ALTER TABLE ... SET SCHEMA (linhas, índices, checks e as chaves internas vão junto);</item>
    /// <item>a sequência dos números de conta, com o valor atual;</item>
    /// <item>a função de dígito, antes de recriar os checks que passam a citá-la com o schema;</item>
    /// <item>o trigger de imutabilidade dos lançamentos, agora com uma função de Contas.</item>
    /// </list>
    /// Roda depois da migration do núcleo antigo que remove as chaves estrangeiras vindas de fora. O Down é explícito com
    /// newSchema public, como na spec 018.
    /// </summary>
    internal partial class MoverParaSchemaContas : Migration
    {
        private static readonly string[] Tabelas = ["bancos", "carteiras", "contas_externas", "lancamentos"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_contas_externas_digito_conta",
                table: "contas_externas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_carteiras_digito_conta",
                table: "carteiras");

            migrationBuilder.EnsureSchema(
                name: "contas");

            foreach (var tabela in Tabelas)
            {
                migrationBuilder.RenameTable(
                    name: tabela,
                    newName: tabela,
                    newSchema: "contas");
            }

            migrationBuilder.RenameSequence(
                name: "seq_numero_conta_one_bank",
                newName: "seq_numero_conta_one_bank",
                newSchema: "contas");

            migrationBuilder.Sql(SqlContas.Ler("Procedures/MoverFuncaoDigitoParaContas.sql"));

            migrationBuilder.AddCheckConstraint(
                name: "ck_contas_externas_digito_conta",
                schema: "contas",
                table: "contas_externas",
                sql: "digito_conta = contas.calcular_digito_conta(agencia, numero_conta)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_carteiras_digito_conta",
                schema: "contas",
                table: "carteiras",
                sql: "digito_conta = contas.calcular_digito_conta(agencia, numero_conta)");

            migrationBuilder.Sql(SqlContas.Ler("Procedures/ProtegerLancamentosEmContas.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlContas.Ler("Procedures/RemoverProtecaoLancamentosEmContas.sql"));

            migrationBuilder.DropCheckConstraint(
                name: "ck_contas_externas_digito_conta",
                schema: "contas",
                table: "contas_externas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_carteiras_digito_conta",
                schema: "contas",
                table: "carteiras");

            migrationBuilder.Sql(SqlContas.Ler("Procedures/DevolverFuncaoDigitoParaPublic.sql"));

            // Explícito: com newSchema nulo, o Npgsql só renomearia dentro de contas.
            foreach (var tabela in Tabelas)
            {
                migrationBuilder.RenameTable(
                    name: tabela,
                    schema: "contas",
                    newName: tabela,
                    newSchema: "public");
            }

            migrationBuilder.RenameSequence(
                name: "seq_numero_conta_one_bank",
                schema: "contas",
                newName: "seq_numero_conta_one_bank",
                newSchema: "public");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contas_externas_digito_conta",
                table: "contas_externas",
                sql: "digito_conta = calcular_digito_conta(agencia, numero_conta)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_carteiras_digito_conta",
                table: "carteiras",
                sql: "digito_conta = calcular_digito_conta(agencia, numero_conta)");
        }
    }
}
