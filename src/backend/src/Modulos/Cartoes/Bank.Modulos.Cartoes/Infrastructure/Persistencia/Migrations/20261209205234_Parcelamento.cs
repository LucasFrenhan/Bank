using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Parcelamento e adiantamento de fatura (specs/026-parcelamento-compras, R2, R4, R5, R11; data-model §2 a §5), gerada e
    /// reordenada: colunas novas com padrão, <c>total</c> criado nulo, preenchido com o valor
    /// (<c>PreencherTotaisParcelamento.sql</c>) e só então obrigatório; troca dos índices únicos de faturas e lançamentos.
    /// </summary>
    internal partial class Parcelamento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_lancamentos_fatura_compra_id",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropIndex(
                name: "ix_faturas_nao_liberadas",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropIndex(
                name: "ux_faturas_cartao_competencia",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_faturas_pagamento_coerente",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.AddColumn<short>(
                name: "numero_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<short>(
                name: "quantidade_parcelas",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<short>(
                name: "sequencia",
                schema: "cartoes",
                table: "faturas",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<decimal>(
                name: "juros_percentual",
                schema: "cartoes",
                table: "compras_cartao",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<short>(
                name: "parcelas",
                schema: "cartoes",
                table: "compras_cartao",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<decimal>(
                name: "total",
                schema: "cartoes",
                table: "compras_cartao",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "parcelas",
                schema: "cartoes",
                table: "autorizacoes_cartao",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<decimal>(
                name: "total",
                schema: "cartoes",
                table: "autorizacoes_cartao",
                type: "numeric(18,2)",
                nullable: true);

            // Total das compras e autorizações anteriores = valor (à vista), e só então obrigatório.
            migrationBuilder.Sql(SqlCartoes.Ler("Procedures/PreencherTotaisParcelamento.sql"));
            migrationBuilder.AlterColumn<decimal>(
                name: "total", schema: "cartoes", table: "compras_cartao", type: "numeric(18,2)", nullable: false,
                oldClrType: typeof(decimal), oldType: "numeric(18,2)", oldNullable: true);
            migrationBuilder.AlterColumn<decimal>(
                name: "total", schema: "cartoes", table: "autorizacoes_cartao", type: "numeric(18,2)", nullable: false,
                oldClrType: typeof(decimal), oldType: "numeric(18,2)", oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_fatura_compra_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura",
                columns: new[] { "compra_id", "numero_parcela" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_fatura_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura",
                sql: "numero_parcela BETWEEN 1 AND quantidade_parcelas AND quantidade_parcelas <= 24");

            migrationBuilder.CreateIndex(
                name: "ix_faturas_nao_liberadas",
                schema: "cartoes",
                table: "faturas",
                column: "fechamento",
                filter: "liberada_em IS NULL AND paga_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_faturas_cartao_competencia_sequencia",
                schema: "cartoes",
                table: "faturas",
                columns: new[] { "cartao_id", "competencia", "sequencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_faturas_nao_paga_por_competencia",
                schema: "cartoes",
                table: "faturas",
                columns: new[] { "cartao_id", "competencia" },
                unique: true,
                filter: "paga_em IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_faturas_pagamento_coerente",
                schema: "cartoes",
                table: "faturas",
                sql: "num_nonnulls(paga_em, taxa_juros_mensal, dias_atraso, juros, valor_pago, chave_idempotencia) IN (0, 6) AND (paga_em IS NULL OR ((liberada_em IS NOT NULL OR (dias_atraso = 0 AND juros = 0)) AND dias_atraso >= 0 AND juros >= 0 AND valor_pago = total + juros))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_faturas_sequencia",
                schema: "cartoes",
                table: "faturas",
                sql: "sequencia >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_compras_cartao_parcelas",
                schema: "cartoes",
                table: "compras_cartao",
                sql: "parcelas BETWEEN 1 AND 24 AND total >= valor AND juros_percentual >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_lancamentos_fatura_compra_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_fatura_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropIndex(
                name: "ix_faturas_nao_liberadas",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropIndex(
                name: "ux_faturas_cartao_competencia_sequencia",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropIndex(
                name: "ux_faturas_nao_paga_por_competencia",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_faturas_pagamento_coerente",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_faturas_sequencia",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_compras_cartao_parcelas",
                schema: "cartoes",
                table: "compras_cartao");

            migrationBuilder.DropColumn(
                name: "numero_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropColumn(
                name: "quantidade_parcelas",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropColumn(
                name: "sequencia",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropColumn(
                name: "juros_percentual",
                schema: "cartoes",
                table: "compras_cartao");

            migrationBuilder.DropColumn(
                name: "parcelas",
                schema: "cartoes",
                table: "compras_cartao");

            migrationBuilder.DropColumn(
                name: "total",
                schema: "cartoes",
                table: "compras_cartao");

            migrationBuilder.DropColumn(
                name: "parcelas",
                schema: "cartoes",
                table: "autorizacoes_cartao");

            migrationBuilder.DropColumn(
                name: "total",
                schema: "cartoes",
                table: "autorizacoes_cartao");

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_fatura_compra_id",
                schema: "cartoes",
                table: "lancamentos_fatura",
                column: "compra_id",
                unique: true);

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

            migrationBuilder.AddCheckConstraint(
                name: "ck_faturas_pagamento_coerente",
                schema: "cartoes",
                table: "faturas",
                sql: "num_nonnulls(paga_em, taxa_juros_mensal, dias_atraso, juros, valor_pago, chave_idempotencia) IN (0, 6) AND (paga_em IS NULL OR (liberada_em IS NOT NULL AND dias_atraso >= 0 AND juros >= 0 AND valor_pago = total + juros))");
        }
    }
}
