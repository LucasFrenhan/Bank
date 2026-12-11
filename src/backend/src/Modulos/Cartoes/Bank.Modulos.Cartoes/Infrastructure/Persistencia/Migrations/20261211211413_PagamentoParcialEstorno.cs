using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// Pagamento parcial e estorno (specs/027-pagamento-parcial-estorno, R2, R3, R11; data-model §1), gerada e reordenada:
    /// <c>debitos</c> criada nula, preenchida com o total (e <c>valor_liberado</c> nas pagas) por
    /// <c>PreencherFaturasPagamentoParcial.sql</c> e só então obrigatória, antes dos checks novos; tabelas
    /// <c>estornos</c> e <c>avisos_estorno</c>.
    /// </summary>
    internal partial class PagamentoParcialEstorno : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_lancamentos_fatura_compra_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_fatura_valor_positivo",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropIndex(
                name: "ix_faturas_nao_liberadas",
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

            migrationBuilder.AlterColumn<Guid>(
                name: "compra_id",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "estorno_id",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "fatura_origem_id",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "lancamento_origem_id",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "taxa_percentual",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Compra");

            migrationBuilder.AddColumn<decimal>(
                name: "valor_juros",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "creditos",
                schema: "cartoes",
                table: "faturas",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "debitos",
                schema: "cartoes",
                table: "faturas",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "encerrada_em",
                schema: "cartoes",
                table: "faturas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "juros_lancados",
                schema: "cartoes",
                table: "faturas",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "valor_liberado",
                schema: "cartoes",
                table: "faturas",
                type: "numeric(18,2)",
                nullable: true);

            // Débitos = total e, nas pagas, valor liberado = total (R11); só então obrigatória.
            migrationBuilder.Sql(SqlCartoes.Ler("Procedures/PreencherFaturasPagamentoParcial.sql"));
            migrationBuilder.AlterColumn<decimal>(
                name: "debitos", schema: "cartoes", table: "faturas", type: "numeric(18,2)", nullable: false,
                oldClrType: typeof(decimal), oldType: "numeric(18,2)", oldNullable: true);

            migrationBuilder.CreateTable(
                name: "avisos_estorno",
                schema: "cartoes",
                columns: table => new
                {
                    aviso_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    autorizacao_bandeira_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estorno_bandeira_id = table.Column<Guid>(type: "uuid", nullable: false),
                    resultado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recebido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_avisos_estorno", x => x.aviso_id);
                    table.CheckConstraint("ck_avisos_estorno_resultado", "resultado IN ('Aplicado', 'Ignorado', 'CompraDesconhecida')");
                    table.CheckConstraint("ck_avisos_estorno_tipo", "tipo IN ('estorno-aprovado', 'estorno-recusado')");
                });

            migrationBuilder.CreateTable(
                name: "estornos",
                schema: "cartoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    compra_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cobranca_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    chave_idempotencia = table.Column<Guid>(type: "uuid", nullable: true),
                    estorno_bandeira_id = table.Column<Guid>(type: "uuid", nullable: true),
                    valor = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    solicitado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    enviado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decidido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_estornos", x => x.id);
                    table.CheckConstraint("ck_estornos_decisao", "(estado = 'AguardandoBandeira') = (decidido_em IS NULL) AND (motivo IS NULL OR estado = 'Recusado') AND (estado <> 'Recusado' OR motivo IS NOT NULL)");
                    table.CheckConstraint("ck_estornos_envio", "(estorno_bandeira_id IS NULL) = (enviado_em IS NULL)");
                    table.CheckConstraint("ck_estornos_origem", "(origem = 'Cobrador' AND chave_idempotencia IS NOT NULL) OR (origem = 'Bandeira' AND chave_idempotencia IS NULL AND estorno_bandeira_id IS NOT NULL)");
                    table.CheckConstraint("ck_estornos_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_estornos_cartoes",
                        column: x => x.cartao_id,
                        principalSchema: "cartoes",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_estornos_compras",
                        column: x => x.compra_id,
                        principalSchema: "cartoes",
                        principalTable: "compras_cartao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_fatura_compra_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura",
                columns: new[] { "compra_id", "numero_parcela" },
                unique: true,
                filter: "tipo = 'Compra'");

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_fatura_estorno_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura",
                columns: new[] { "estorno_id", "numero_parcela" },
                unique: true,
                filter: "tipo IN ('Estorno', 'CreditoEstorno') AND lancamento_origem_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_fatura_fatura_origem_tipo",
                schema: "cartoes",
                table: "lancamentos_fatura",
                columns: new[] { "fatura_origem_id", "tipo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_fatura_lancamento_origem_tipo",
                schema: "cartoes",
                table: "lancamentos_fatura",
                columns: new[] { "lancamento_origem_id", "tipo" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_fatura_tipo",
                schema: "cartoes",
                table: "lancamentos_fatura",
                sql: "tipo IN ('Compra', 'SaldoAnterior', 'JurosSaldoAnterior', 'Estorno', 'CreditoEstorno', 'CreditoTransferido')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_fatura_valor_juros",
                schema: "cartoes",
                table: "lancamentos_fatura",
                sql: "valor_juros BETWEEN 0 AND abs(valor)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_fatura_valor_por_tipo",
                schema: "cartoes",
                table: "lancamentos_fatura",
                sql: "(tipo IN ('Estorno', 'CreditoEstorno') AND valor < 0) OR (tipo NOT IN ('Estorno', 'CreditoEstorno') AND valor > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_fatura_vinculos",
                schema: "cartoes",
                table: "lancamentos_fatura",
                sql: "(tipo IN ('SaldoAnterior', 'JurosSaldoAnterior')) = (compra_id IS NULL) AND (tipo IN ('SaldoAnterior', 'JurosSaldoAnterior')) = (fatura_origem_id IS NOT NULL) AND (tipo = 'JurosSaldoAnterior') = (taxa_percentual IS NOT NULL) AND (tipo NOT IN ('Estorno', 'CreditoEstorno', 'CreditoTransferido') OR estorno_id IS NOT NULL) AND (tipo <> 'CreditoTransferido' OR lancamento_origem_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_faturas_nao_liberadas",
                schema: "cartoes",
                table: "faturas",
                column: "fechamento",
                filter: "liberada_em IS NULL AND paga_em IS NULL AND encerrada_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_faturas_nao_paga_por_competencia",
                schema: "cartoes",
                table: "faturas",
                columns: new[] { "cartao_id", "competencia" },
                unique: true,
                filter: "paga_em IS NULL AND encerrada_em IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_faturas_debitos_creditos",
                schema: "cartoes",
                table: "faturas",
                sql: "total = GREATEST(0, debitos - creditos) AND creditos >= 0 AND juros_lancados BETWEEN 0 AND debitos");

            migrationBuilder.AddCheckConstraint(
                name: "ck_faturas_encerrada",
                schema: "cartoes",
                table: "faturas",
                sql: "encerrada_em IS NULL OR (paga_em IS NULL AND liberada_em IS NULL AND total = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_faturas_pagamento_coerente",
                schema: "cartoes",
                table: "faturas",
                sql: "num_nonnulls(paga_em, taxa_juros_mensal, dias_atraso, juros, valor_pago, chave_idempotencia, valor_liberado) IN (0, 7) AND (paga_em IS NULL OR (dias_atraso >= 0 AND juros >= 0 AND valor_pago > 0 AND valor_pago <= total + juros AND valor_liberado BETWEEN 0 AND valor_pago AND (liberada_em IS NOT NULL OR (dias_atraso = 0 AND juros = 0 AND valor_pago = total))))");

            migrationBuilder.CreateIndex(
                name: "ix_estornos_aguardando",
                schema: "cartoes",
                table: "estornos",
                column: "enviado_em",
                filter: "estado = 'AguardandoBandeira'");

            migrationBuilder.CreateIndex(
                name: "ix_estornos_cartao_id",
                schema: "cartoes",
                table: "estornos",
                column: "cartao_id");

            migrationBuilder.CreateIndex(
                name: "ix_estornos_cobranca_id",
                schema: "cartoes",
                table: "estornos",
                column: "cobranca_id");

            migrationBuilder.CreateIndex(
                name: "ux_estornos_ativo_por_compra",
                schema: "cartoes",
                table: "estornos",
                column: "compra_id",
                unique: true,
                filter: "estado IN ('AguardandoBandeira', 'Aprovado')");

            migrationBuilder.CreateIndex(
                name: "ux_estornos_compra_chave",
                schema: "cartoes",
                table: "estornos",
                columns: new[] { "compra_id", "chave_idempotencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_estornos_estorno_bandeira_id",
                schema: "cartoes",
                table: "estornos",
                column: "estorno_bandeira_id",
                unique: true,
                filter: "estorno_bandeira_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_lancamentos_fatura_estornos",
                schema: "cartoes",
                table: "lancamentos_fatura",
                column: "estorno_id",
                principalSchema: "cartoes",
                principalTable: "estornos",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lancamentos_fatura_fatura_origem",
                schema: "cartoes",
                table: "lancamentos_fatura",
                column: "fatura_origem_id",
                principalSchema: "cartoes",
                principalTable: "faturas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_lancamentos_fatura_lancamento_origem",
                schema: "cartoes",
                table: "lancamentos_fatura",
                column: "lancamento_origem_id",
                principalSchema: "cartoes",
                principalTable: "lancamentos_fatura",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_lancamentos_fatura_estornos",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropForeignKey(
                name: "fk_lancamentos_fatura_fatura_origem",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropForeignKey(
                name: "fk_lancamentos_fatura_lancamento_origem",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropTable(
                name: "avisos_estorno",
                schema: "cartoes");

            migrationBuilder.DropTable(
                name: "estornos",
                schema: "cartoes");

            migrationBuilder.DropIndex(
                name: "ux_lancamentos_fatura_compra_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropIndex(
                name: "ux_lancamentos_fatura_estorno_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropIndex(
                name: "ux_lancamentos_fatura_fatura_origem_tipo",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropIndex(
                name: "ux_lancamentos_fatura_lancamento_origem_tipo",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_fatura_tipo",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_fatura_valor_juros",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_fatura_valor_por_tipo",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_fatura_vinculos",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropIndex(
                name: "ix_faturas_nao_liberadas",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropIndex(
                name: "ux_faturas_nao_paga_por_competencia",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_faturas_debitos_creditos",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_faturas_encerrada",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_faturas_pagamento_coerente",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropColumn(
                name: "estorno_id",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropColumn(
                name: "fatura_origem_id",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropColumn(
                name: "lancamento_origem_id",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropColumn(
                name: "taxa_percentual",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropColumn(
                name: "tipo",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropColumn(
                name: "valor_juros",
                schema: "cartoes",
                table: "lancamentos_fatura");

            migrationBuilder.DropColumn(
                name: "creditos",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropColumn(
                name: "debitos",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropColumn(
                name: "encerrada_em",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropColumn(
                name: "juros_lancados",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.DropColumn(
                name: "valor_liberado",
                schema: "cartoes",
                table: "faturas");

            migrationBuilder.AlterColumn<Guid>(
                name: "compra_id",
                schema: "cartoes",
                table: "lancamentos_fatura",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_fatura_compra_parcela",
                schema: "cartoes",
                table: "lancamentos_fatura",
                columns: new[] { "compra_id", "numero_parcela" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_fatura_valor_positivo",
                schema: "cartoes",
                table: "lancamentos_fatura",
                sql: "valor > 0");

            migrationBuilder.CreateIndex(
                name: "ix_faturas_nao_liberadas",
                schema: "cartoes",
                table: "faturas",
                column: "fechamento",
                filter: "liberada_em IS NULL AND paga_em IS NULL");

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
        }
    }
}
