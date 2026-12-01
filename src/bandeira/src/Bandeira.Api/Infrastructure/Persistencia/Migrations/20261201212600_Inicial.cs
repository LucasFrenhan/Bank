using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1861 // código gerado: arrays constantes dos índices compostos

namespace Bandeira.Api.Infrastructure.Persistencia.Migrations
{
    /// <summary>Schema inicial da bandeira (specs/025-bandeira-externa, data-model §2).</summary>
    internal partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "bandeira");

            migrationBuilder.CreateTable(
                name: "cartoes",
                schema: "bandeira",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    emissor = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    chave_registro = table.Column<Guid>(type: "uuid", nullable: false),
                    hash_requisicao_registro = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    impressao_numero = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ultimos_digitos = table.Column<string>(type: "char(4)", nullable: false),
                    rede = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    validade = table.Column<string>(type: "char(5)", nullable: false),
                    limite_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    limite_utilizado = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    versao_limite = table.Column<long>(type: "bigint", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cartoes", x => x.id);
                    table.CheckConstraint("ck_cartoes_estado", "estado IN ('Ativo', 'Bloqueado')");
                    table.CheckConstraint("ck_cartoes_limite_total", "limite_total > 0");
                    table.CheckConstraint("ck_cartoes_rede", "rede IN ('visa', 'mastercard')");
                    table.CheckConstraint("ck_cartoes_versao_limite", "versao_limite >= 1");
                });

            migrationBuilder.CreateTable(
                name: "autorizacoes",
                schema: "bandeira",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: true),
                    emissor = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    chave_idempotencia = table.Column<Guid>(type: "uuid", nullable: false),
                    hash_requisicao = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    moeda = table.Column<string>(type: "char(3)", nullable: false),
                    estabelecimento = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    parcelas = table.Column<short>(type: "smallint", nullable: false),
                    resultado = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    motivo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    codigo_autorizacao = table.Column<string>(type: "char(6)", nullable: true),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    reservada_ate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_autorizacoes", x => x.id);
                    table.CheckConstraint("ck_autorizacoes_coerencia", "(resultado = 'Aprovada' AND motivo IS NULL AND codigo_autorizacao IS NOT NULL AND estado IS NOT NULL AND reservada_ate IS NOT NULL AND cartao_id IS NOT NULL) OR (resultado = 'Recusada' AND motivo IS NOT NULL AND codigo_autorizacao IS NULL AND estado IS NULL AND reservada_ate IS NULL)");
                    table.CheckConstraint("ck_autorizacoes_estado", "estado IS NULL OR estado IN ('Reservada', 'Confirmada', 'Desfeita')");
                    table.CheckConstraint("ck_autorizacoes_moeda", "moeda = 'BRL'");
                    table.CheckConstraint("ck_autorizacoes_parcelas", "parcelas >= 1");
                    table.CheckConstraint("ck_autorizacoes_resultado", "resultado IN ('Aprovada', 'Recusada')");
                    table.CheckConstraint("ck_autorizacoes_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_autorizacoes_cartao",
                        column: x => x.cartao_id,
                        principalSchema: "bandeira",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "faturas_em_atraso",
                schema: "bandeira",
                columns: table => new
                {
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fatura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    avisada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_faturas_em_atraso", x => new { x.cartao_id, x.fatura_id });
                    table.ForeignKey(
                        name: "fk_faturas_em_atraso_cartao",
                        column: x => x.cartao_id,
                        principalSchema: "bandeira",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pagamentos_fatura",
                schema: "bandeira",
                columns: table => new
                {
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fatura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor_liberado = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    recebido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pagamentos_fatura", x => new { x.cartao_id, x.fatura_id });
                    table.CheckConstraint("ck_pagamentos_fatura_valor", "valor_liberado > 0");
                    table.ForeignKey(
                        name: "fk_pagamentos_fatura_cartao",
                        column: x => x.cartao_id,
                        principalSchema: "bandeira",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_autorizacoes_cartao_id",
                schema: "bandeira",
                table: "autorizacoes",
                column: "cartao_id");

            migrationBuilder.CreateIndex(
                name: "ix_autorizacoes_reservadas",
                schema: "bandeira",
                table: "autorizacoes",
                column: "reservada_ate",
                filter: "estado = 'Reservada'");

            migrationBuilder.CreateIndex(
                name: "ux_autorizacoes_emissor_chave",
                schema: "bandeira",
                table: "autorizacoes",
                columns: new[] { "emissor", "chave_idempotencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_cartoes_emissor_chave_registro",
                schema: "bandeira",
                table: "cartoes",
                columns: new[] { "emissor", "chave_registro" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_cartoes_impressao_numero",
                schema: "bandeira",
                table: "cartoes",
                column: "impressao_numero",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "autorizacoes",
                schema: "bandeira");

            migrationBuilder.DropTable(
                name: "faturas_em_atraso",
                schema: "bandeira");

            migrationBuilder.DropTable(
                name: "pagamentos_fatura",
                schema: "bandeira");

            migrationBuilder.DropTable(
                name: "cartoes",
                schema: "bandeira");
        }
    }
}
