using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Migrations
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
                name: "cobrancas");

            migrationBuilder.CreateTable(
                name: "cobrancas",
                schema: "cobrancas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "char(8)", nullable: false),
                    lojista_usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    carteira_destino_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    pagador_usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    codigo_bandeira = table.Column<string>(type: "char(3)", nullable: true),
                    ultimos_digitos_cartao = table.Column<string>(type: "char(4)", nullable: true),
                    codigo_autorizacao = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: true),
                    paga_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ultima_recusa_motivo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ultima_recusa_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cancelada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cobrancas", x => x.id);
                    table.CheckConstraint("ck_cobrancas_cancelada_coerente", "(status = 'Cancelada') = (cancelada_em IS NOT NULL)");
                    table.CheckConstraint("ck_cobrancas_codigo", "codigo ~ '^[2-9A-HJKMNP-TV-Z]{8}$'");
                    table.CheckConstraint("ck_cobrancas_paga_coerente", "num_nonnulls(pagador_usuario_id, codigo_bandeira, ultimos_digitos_cartao, codigo_autorizacao, paga_em) = CASE status WHEN 'Paga' THEN 5 ELSE 0 END");
                    table.CheckConstraint("ck_cobrancas_recusa_coerente", "(ultima_recusa_motivo IS NULL) = (ultima_recusa_em IS NULL)");
                    table.CheckConstraint("ck_cobrancas_recusa_motivo", "ultima_recusa_motivo IN ('CartaoNaoAutorizado', 'FaturaVencida', 'LimiteInsuficiente')");
                    table.CheckConstraint("ck_cobrancas_status", "status IN ('Pendente', 'Paga', 'Cancelada')");
                    table.CheckConstraint("ck_cobrancas_ultimos_digitos", "ultimos_digitos_cartao ~ '^[0-9]{4}$'");
                    table.CheckConstraint("ck_cobrancas_valor_positivo", "valor > 0");
                });

            migrationBuilder.CreateTable(
                name: "recebiveis",
                schema: "cobrancas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cobranca_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lojista_usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    carteira_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor_bruto = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    taxa = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    valor_liquido = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    data_prevista = table.Column<DateOnly>(type: "date", nullable: false),
                    situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recebido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    chave_idempotencia = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recebiveis", x => x.id);
                    table.CheckConstraint("ck_recebiveis_situacao", "situacao IN ('Pendente', 'Liquidado', 'Antecipado')");
                    table.CheckConstraint("ck_recebiveis_situacao_coerente", "(situacao = 'Pendente') = (recebido_em IS NULL) AND (situacao = 'Antecipado') = (chave_idempotencia IS NOT NULL) AND (situacao = 'Antecipado' OR taxa = 0)");
                    table.CheckConstraint("ck_recebiveis_valores", "valor_bruto > 0 AND taxa >= 0 AND valor_liquido > 0 AND valor_liquido = valor_bruto - taxa");
                    table.ForeignKey(
                        name: "fk_recebiveis_cobrancas",
                        column: x => x.cobranca_id,
                        principalSchema: "cobrancas",
                        principalTable: "cobrancas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cobrancas_carteira_destino_id",
                schema: "cobrancas",
                table: "cobrancas",
                column: "carteira_destino_id");

            migrationBuilder.CreateIndex(
                name: "ix_cobrancas_codigo_bandeira",
                schema: "cobrancas",
                table: "cobrancas",
                column: "codigo_bandeira");

            migrationBuilder.CreateIndex(
                name: "ix_cobrancas_lojista",
                schema: "cobrancas",
                table: "cobrancas",
                columns: new[] { "lojista_usuario_id", "criado_em", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_cobrancas_pagador_usuario_id",
                schema: "cobrancas",
                table: "cobrancas",
                column: "pagador_usuario_id");

            migrationBuilder.CreateIndex(
                name: "ux_cobrancas_codigo",
                schema: "cobrancas",
                table: "cobrancas",
                column: "codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_recebiveis_carteira_id",
                schema: "cobrancas",
                table: "recebiveis",
                column: "carteira_id");

            migrationBuilder.CreateIndex(
                name: "ix_recebiveis_devidos",
                schema: "cobrancas",
                table: "recebiveis",
                column: "data_prevista",
                filter: "situacao = 'Pendente'");

            migrationBuilder.CreateIndex(
                name: "ix_recebiveis_lojista",
                schema: "cobrancas",
                table: "recebiveis",
                columns: new[] { "lojista_usuario_id", "criado_em", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ux_recebiveis_chave",
                schema: "cobrancas",
                table: "recebiveis",
                columns: new[] { "lojista_usuario_id", "chave_idempotencia" },
                unique: true,
                filter: "chave_idempotencia IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_recebiveis_cobranca_id",
                schema: "cobrancas",
                table: "recebiveis",
                column: "cobranca_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recebiveis",
                schema: "cobrancas");

            migrationBuilder.DropTable(
                name: "cobrancas",
                schema: "cobrancas");
        }
    }
}
