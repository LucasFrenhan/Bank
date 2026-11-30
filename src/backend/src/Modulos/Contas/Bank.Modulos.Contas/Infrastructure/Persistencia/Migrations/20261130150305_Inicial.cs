using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Bank.Modulos.Contas.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Estado do contexto gerado do modelo (specs/024-remover-nucleo-antigo, research R6): cria o schema e tudo o que é do
    /// contexto num banco vazio. Num banco na main anterior à spec 024, não roda: a conversão do coordenador só a registra no
    /// histórico (research R7).
    /// </summary>
    internal partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "contas");

            // Antes das tabelas: os CHECK de dígito de carteiras e contas_externas citam a função (research R6).
            migrationBuilder.Sql(SqlContas.Ler("Procedures/CriarFuncaoDigitoConta.sql"));

            migrationBuilder.CreateSequence(
                name: "seq_numero_conta_one_bank",
                schema: "contas",
                maxValue: 99999999L);

            migrationBuilder.CreateTable(
                name: "bancos",
                schema: "contas",
                columns: table => new
                {
                    codigo = table.Column<string>(type: "char(3)", nullable: false),
                    nome = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bancos", x => x.codigo);
                });

            migrationBuilder.CreateTable(
                name: "carteiras",
                schema: "contas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    saldo = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    moeda = table.Column<string>(type: "char(3)", nullable: false, defaultValueSql: "'BRL'"),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    codigo_banco = table.Column<string>(type: "char(3)", nullable: false),
                    agencia = table.Column<string>(type: "char(4)", nullable: false),
                    numero_conta = table.Column<string>(type: "char(8)", nullable: false),
                    digito_conta = table.Column<string>(type: "char(1)", nullable: false),
                    tipo_conta_bancaria = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_carteiras", x => x.id);
                    table.CheckConstraint("ck_carteiras_codigo_banco", "codigo_banco = '001'");
                    table.CheckConstraint("ck_carteiras_digito_conta", "digito_conta = contas.calcular_digito_conta(agencia, numero_conta)");
                    table.CheckConstraint("ck_carteiras_formato_conta", "agencia ~ '^[0-9]{4}$' AND numero_conta ~ '^[0-9]{8}$' AND digito_conta ~ '^[0-9]$'");
                    table.CheckConstraint("ck_carteiras_moeda", "moeda = 'BRL'");
                    table.CheckConstraint("ck_carteiras_saldo_nao_negativo", "saldo >= 0");
                    table.CheckConstraint("ck_carteiras_tipo_conta_bancaria", "tipo_conta_bancaria IN ('conta_corrente', 'conta_poupanca')");
                    table.ForeignKey(
                        name: "fk_carteiras_bancos_codigo_banco",
                        column: x => x.codigo_banco,
                        principalSchema: "contas",
                        principalTable: "bancos",
                        principalColumn: "codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "contas_externas",
                schema: "contas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo_banco = table.Column<string>(type: "char(3)", nullable: false),
                    agencia = table.Column<string>(type: "char(4)", nullable: false),
                    numero_conta = table.Column<string>(type: "char(8)", nullable: false),
                    digito_conta = table.Column<string>(type: "char(1)", nullable: false),
                    tipo_conta_bancaria = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    titular_nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    titular_documento = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contas_externas", x => x.id);
                    table.CheckConstraint("ck_contas_externas_codigo_banco", "codigo_banco <> '001'");
                    table.CheckConstraint("ck_contas_externas_digito_conta", "digito_conta = contas.calcular_digito_conta(agencia, numero_conta)");
                    table.CheckConstraint("ck_contas_externas_formato_conta", "agencia ~ '^[0-9]{4}$' AND numero_conta ~ '^[0-9]{8}$' AND digito_conta ~ '^[0-9]$'");
                    table.CheckConstraint("ck_contas_externas_tipo_conta_bancaria", "tipo_conta_bancaria IN ('conta_corrente', 'conta_poupanca')");
                    table.CheckConstraint("ck_contas_externas_titular_documento", "titular_documento ~ '^([0-9]{11}|[0-9]{14})$'");
                    table.ForeignKey(
                        name: "fk_contas_externas_bancos_codigo_banco",
                        column: x => x.codigo_banco,
                        principalSchema: "contas",
                        principalTable: "bancos",
                        principalColumn: "codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lancamentos",
                schema: "contas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    carteira_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    direcao = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    tipo_origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    origem_id = table.Column<Guid>(type: "uuid", nullable: true),
                    descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lancamentos", x => x.id);
                    table.CheckConstraint("ck_lancamentos_direcao", "direcao IN ('Entrada', 'Saida')");
                    table.CheckConstraint("ck_lancamentos_origem", "(tipo = 'Abertura') = (origem_id IS NULL) AND (tipo_origem IS NULL) = (origem_id IS NULL) AND (tipo = 'Transferencia') = (tipo_origem IS NOT DISTINCT FROM 'Transferencia') AND (tipo = 'PagamentoFatura') = (tipo_origem IS NOT DISTINCT FROM 'Fatura') AND (tipo IN ('LiquidacaoRecebivel', 'AntecipacaoRecebivel')) = (tipo_origem IS NOT DISTINCT FROM 'Recebivel')");
                    table.CheckConstraint("ck_lancamentos_tipo", "tipo IN ('Abertura', 'Transferencia', 'PagamentoFatura', 'LiquidacaoRecebivel', 'AntecipacaoRecebivel')");
                    table.CheckConstraint("ck_lancamentos_tipo_origem", "tipo_origem IS NULL OR tipo_origem IN ('Transferencia', 'Fatura', 'Recebivel')");
                    table.CheckConstraint("ck_lancamentos_valor_positivo", "valor > 0");
                    table.ForeignKey(
                        name: "fk_lancamentos_carteiras",
                        column: x => x.carteira_id,
                        principalSchema: "contas",
                        principalTable: "carteiras",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "contas",
                table: "bancos",
                columns: new[] { "codigo", "nome" },
                values: new object[,]
                {
                    { "001", "One Bank" },
                    { "002", "Banco Aurora" },
                    { "003", "Banco Horizonte" },
                    { "004", "Banco Atlântico" },
                    { "005", "Banco Cerrado" }
                });

            migrationBuilder.CreateIndex(
                name: "ux_carteiras_conta_bancaria",
                schema: "contas",
                table: "carteiras",
                columns: new[] { "codigo_banco", "agencia", "numero_conta" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_carteiras_usuario_id",
                schema: "contas",
                table: "carteiras",
                column: "usuario_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_contas_externas_conta_bancaria",
                schema: "contas",
                table: "contas_externas",
                columns: new[] { "codigo_banco", "agencia", "numero_conta" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lancamentos_extrato",
                schema: "contas",
                table: "lancamentos",
                columns: new[] { "carteira_id", "criado_em", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_abertura_por_carteira",
                schema: "contas",
                table: "lancamentos",
                column: "carteira_id",
                unique: true,
                filter: "tipo = 'Abertura'");

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_origem",
                schema: "contas",
                table: "lancamentos",
                columns: new[] { "tipo_origem", "origem_id", "direcao" },
                unique: true,
                filter: "origem_id IS NOT NULL");

            // Imutabilidade dos lançamentos (specs/024-remover-nucleo-antigo, research R6).
            migrationBuilder.Sql(SqlContas.Ler("Procedures/ProtegerLancamentosEmContas.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contas_externas",
                schema: "contas");

            migrationBuilder.DropTable(
                name: "lancamentos",
                schema: "contas");

            migrationBuilder.DropTable(
                name: "carteiras",
                schema: "contas");

            migrationBuilder.DropTable(
                name: "bancos",
                schema: "contas");

            migrationBuilder.DropSequence(
                name: "seq_numero_conta_one_bank",
                schema: "contas");

            migrationBuilder.Sql(SqlContas.Ler("Procedures/RemoverFuncoesDeContas.sql"));
        }
    }
}
