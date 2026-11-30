using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Migrations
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
                name: "cartoes");

            migrationBuilder.CreateTable(
                name: "bandeiras",
                schema: "cartoes",
                columns: table => new
                {
                    codigo = table.Column<string>(type: "char(3)", nullable: false),
                    nome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bandeiras", x => x.codigo);
                });

            migrationBuilder.CreateTable(
                name: "cartoes",
                schema: "cartoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo_bandeira = table.Column<string>(type: "char(3)", nullable: false),
                    nome_impresso = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ultimos_digitos = table.Column<string>(type: "char(4)", nullable: false),
                    validade_ano = table.Column<int>(type: "integer", nullable: false),
                    validade_mes = table.Column<int>(type: "integer", nullable: false),
                    variacao = table.Column<int>(type: "integer", nullable: false),
                    impressao_digital = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false),
                    limite_total = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    limite_utilizado = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cartoes", x => x.id);
                    table.CheckConstraint("ck_cartoes_limite", "limite_total > 0 AND limite_utilizado BETWEEN 0 AND limite_total");
                    table.CheckConstraint("ck_cartoes_ultimos_digitos", "ultimos_digitos ~ '^[0-9]{4}$'");
                    table.CheckConstraint("ck_cartoes_validade", "validade_mes BETWEEN 1 AND 12");
                    table.CheckConstraint("ck_cartoes_variacao", "variacao BETWEEN 0 AND 4");
                    table.ForeignKey(
                        name: "fk_cartoes_bandeiras",
                        column: x => x.codigo_bandeira,
                        principalSchema: "cartoes",
                        principalTable: "bandeiras",
                        principalColumn: "codigo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "autorizacoes_cartao",
                schema: "cartoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cobranca_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pagador_usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: true),
                    codigo_bandeira = table.Column<string>(type: "char(3)", nullable: true),
                    ultimos_digitos = table.Column<string>(type: "char(4)", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    resultado = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    motivo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    codigo_autorizacao = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: true),
                    chave_idempotencia = table.Column<Guid>(type: "uuid", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_autorizacoes_cartao", x => x.id);
                    table.CheckConstraint("ck_autorizacoes_cartao_motivo", "motivo IN ('CartaoNaoAutorizado', 'FaturaVencida', 'LimiteInsuficiente')");
                    table.CheckConstraint("ck_autorizacoes_cartao_resultado", "resultado IN ('Aprovada', 'Recusada')");
                    table.CheckConstraint("ck_autorizacoes_cartao_resultado_coerente", "(resultado = 'Aprovada') = (codigo_autorizacao IS NOT NULL) AND (resultado = 'Aprovada') = (motivo IS NULL) AND (resultado = 'Recusada' OR (cartao_id IS NOT NULL AND codigo_bandeira IS NOT NULL))");
                    table.CheckConstraint("ck_autorizacoes_cartao_ultimos_digitos", "ultimos_digitos ~ '^[0-9]{4}$'");
                    table.CheckConstraint("ck_autorizacoes_cartao_valor_positivo", "valor > 0");
                    table.ForeignKey(
                        name: "fk_autorizacoes_cartao_bandeiras",
                        column: x => x.codigo_bandeira,
                        principalSchema: "cartoes",
                        principalTable: "bandeiras",
                        principalColumn: "codigo",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_autorizacoes_cartao_cartoes",
                        column: x => x.cartao_id,
                        principalSchema: "cartoes",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "faturas",
                schema: "cartoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia = table.Column<DateOnly>(type: "date", nullable: false),
                    inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    fechamento = table.Column<DateOnly>(type: "date", nullable: false),
                    vencimento = table.Column<DateOnly>(type: "date", nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    liberada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    paga_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    taxa_juros_mensal = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    dias_atraso = table.Column<int>(type: "integer", nullable: true),
                    juros = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    valor_pago = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    chave_idempotencia = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_faturas", x => x.id);
                    table.CheckConstraint("ck_faturas_datas", "inicio < fechamento AND fechamento < vencimento AND EXTRACT(DAY FROM competencia) = 1");
                    table.CheckConstraint("ck_faturas_pagamento_coerente", "num_nonnulls(paga_em, taxa_juros_mensal, dias_atraso, juros, valor_pago, chave_idempotencia) IN (0, 6) AND (paga_em IS NULL OR (liberada_em IS NOT NULL AND dias_atraso >= 0 AND juros >= 0 AND valor_pago = total + juros))");
                    table.CheckConstraint("ck_faturas_total", "total >= 0");
                    table.ForeignKey(
                        name: "fk_faturas_cartoes",
                        column: x => x.cartao_id,
                        principalSchema: "cartoes",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "compras_cartao",
                schema: "cartoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cobranca_id = table.Column<Guid>(type: "uuid", nullable: false),
                    autorizacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fatura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estabelecimento = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    data_compra = table.Column<DateOnly>(type: "date", nullable: false),
                    autorizada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_compras_cartao", x => x.id);
                    table.CheckConstraint("ck_compras_cartao_valor_positivo", "valor > 0");
                    table.ForeignKey(
                        name: "fk_compras_cartao_autorizacoes",
                        column: x => x.autorizacao_id,
                        principalSchema: "cartoes",
                        principalTable: "autorizacoes_cartao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_compras_cartao_cartoes",
                        column: x => x.cartao_id,
                        principalSchema: "cartoes",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_compras_cartao_faturas",
                        column: x => x.fatura_id,
                        principalSchema: "cartoes",
                        principalTable: "faturas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lancamentos_fatura",
                schema: "cartoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fatura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    compra_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estabelecimento = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    data_compra = table.Column<DateOnly>(type: "date", nullable: false),
                    lancado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lancamentos_fatura", x => x.id);
                    table.CheckConstraint("ck_lancamentos_fatura_valor_positivo", "valor > 0");
                    table.ForeignKey(
                        name: "fk_lancamentos_fatura_compras",
                        column: x => x.compra_id,
                        principalSchema: "cartoes",
                        principalTable: "compras_cartao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lancamentos_fatura_faturas",
                        column: x => x.fatura_id,
                        principalSchema: "cartoes",
                        principalTable: "faturas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "cartoes",
                table: "bandeiras",
                columns: new[] { "codigo", "nome" },
                values: new object[,]
                {
                    { "001", "Visa" },
                    { "002", "Mastercard" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_autorizacoes_cartao_cartao_id",
                schema: "cartoes",
                table: "autorizacoes_cartao",
                column: "cartao_id");

            migrationBuilder.CreateIndex(
                name: "ix_autorizacoes_cartao_codigo_bandeira",
                schema: "cartoes",
                table: "autorizacoes_cartao",
                column: "codigo_bandeira");

            migrationBuilder.CreateIndex(
                name: "ux_autorizacoes_cartao_chave",
                schema: "cartoes",
                table: "autorizacoes_cartao",
                columns: new[] { "pagador_usuario_id", "chave_idempotencia" },
                unique: true,
                filter: "resultado = 'Aprovada'");

            migrationBuilder.CreateIndex(
                name: "ux_autorizacoes_cartao_cobranca_aprovada",
                schema: "cartoes",
                table: "autorizacoes_cartao",
                column: "cobranca_id",
                unique: true,
                filter: "resultado = 'Aprovada'");

            migrationBuilder.CreateIndex(
                name: "ix_cartoes_codigo_bandeira",
                schema: "cartoes",
                table: "cartoes",
                column: "codigo_bandeira");

            migrationBuilder.CreateIndex(
                name: "ux_cartoes_impressao_digital",
                schema: "cartoes",
                table: "cartoes",
                column: "impressao_digital",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_cartoes_usuario_id",
                schema: "cartoes",
                table: "cartoes",
                column: "usuario_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_compras_cartao_cartao_id",
                schema: "cartoes",
                table: "compras_cartao",
                column: "cartao_id");

            migrationBuilder.CreateIndex(
                name: "ix_compras_cartao_fatura_id",
                schema: "cartoes",
                table: "compras_cartao",
                column: "fatura_id");

            migrationBuilder.CreateIndex(
                name: "ux_compras_cartao_autorizacao_id",
                schema: "cartoes",
                table: "compras_cartao",
                column: "autorizacao_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_compras_cartao_cobranca_id",
                schema: "cartoes",
                table: "compras_cartao",
                column: "cobranca_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_faturas_em_aberto",
                schema: "cartoes",
                table: "faturas",
                columns: new[] { "cartao_id", "vencimento" },
                filter: "liberada_em IS NOT NULL AND paga_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_faturas_nao_liberadas",
                schema: "cartoes",
                table: "faturas",
                column: "fechamento",
                filter: "liberada_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_faturas_cartao_competencia",
                schema: "cartoes",
                table: "faturas",
                columns: new[] { "cartao_id", "competencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_faturas_chave",
                schema: "cartoes",
                table: "faturas",
                columns: new[] { "cartao_id", "chave_idempotencia" },
                unique: true,
                filter: "chave_idempotencia IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_lancamentos_fatura_fatura_id",
                schema: "cartoes",
                table: "lancamentos_fatura",
                column: "fatura_id");

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_fatura_compra_id",
                schema: "cartoes",
                table: "lancamentos_fatura",
                column: "compra_id",
                unique: true);

            // Imutabilidade de autorizações, compras e lançamentos de fatura (specs/024-remover-nucleo-antigo, research R6).
            migrationBuilder.Sql(SqlCartoes.Ler("Procedures/ProtegerRegistrosDeCartao.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lancamentos_fatura",
                schema: "cartoes");

            migrationBuilder.DropTable(
                name: "compras_cartao",
                schema: "cartoes");

            migrationBuilder.DropTable(
                name: "autorizacoes_cartao",
                schema: "cartoes");

            migrationBuilder.DropTable(
                name: "faturas",
                schema: "cartoes");

            migrationBuilder.DropTable(
                name: "cartoes",
                schema: "cartoes");

            migrationBuilder.DropTable(
                name: "bandeiras",
                schema: "cartoes");

            migrationBuilder.Sql(SqlCartoes.Ler("Procedures/RemoverFuncaoDeCartoes.sql"));
        }
    }
}
