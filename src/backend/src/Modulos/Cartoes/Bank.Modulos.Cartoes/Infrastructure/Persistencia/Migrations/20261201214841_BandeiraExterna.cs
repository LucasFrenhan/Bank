using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Bandeira externa (specs/025-bandeira-externa, R6 a R9; data-model §1), gerada e reordenada: colunas novas com
    /// padrão, registro inicial, preenchimento pelos dados de hoje (<c>MigrarCartoesParaBandeira.sql</c>) e só então a
    /// remoção de <c>limite_utilizado</c> e os checks de coerência. <c>origem_decisao</c> entra com padrão <c>'Banco'</c>
    /// (o <c>ADD COLUMN ... DEFAULT</c> não dispara o trigger de imutabilidade das autorizações) e o padrão passa a
    /// <c>'Bandeira'</c> em seguida.
    /// </summary>
    internal partial class BandeiraExterna : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_cartoes_limite", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropCheckConstraint(name: "ck_autorizacoes_cartao_motivo", schema: "cartoes", table: "autorizacoes_cartao");

            // 1. Colunas novas, com padrão para as linhas existentes.
            migrationBuilder.AddColumn<string>(
                name: "estado", schema: "cartoes", table: "cartoes", type: "character varying(20)", maxLength: 20, nullable: false,
                defaultValue: "PendenteRegistro");
            migrationBuilder.AddColumn<decimal>(
                name: "limite_disponivel_informado", schema: "cartoes", table: "cartoes", type: "numeric(18,2)", nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<long>(
                name: "versao_limite", schema: "cartoes", table: "cartoes", type: "bigint", nullable: false, defaultValue: 0L);
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "registrado_em", schema: "cartoes", table: "cartoes", type: "timestamp with time zone", nullable: true);
            migrationBuilder.AddColumn<Guid>(
                name: "cartao_bandeira_id", schema: "cartoes", table: "cartoes", type: "uuid", nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "inadimplencia_avisada_em", schema: "cartoes", table: "faturas", type: "timestamp with time zone", nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "autorizacao_bandeira_id", schema: "cartoes", table: "autorizacoes_cartao", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "codigo_recusa_bandeira", schema: "cartoes", table: "autorizacoes_cartao", type: "character varying(40)", maxLength: 40,
                nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "origem_decisao", schema: "cartoes", table: "autorizacoes_cartao", type: "character varying(10)", maxLength: 10,
                nullable: false, defaultValue: "Banco");
            migrationBuilder.AlterColumn<string>(
                name: "origem_decisao", schema: "cartoes", table: "autorizacoes_cartao", type: "character varying(10)", maxLength: 10,
                nullable: false, defaultValue: "Bandeira",
                oldClrType: typeof(string), oldType: "character varying(10)", oldMaxLength: 10, oldDefaultValue: "Banco");

            migrationBuilder.CreateTable(
                name: "registro_inicial_bandeira",
                schema: "cartoes",
                columns: table => new
                {
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    limite_utilizado = table.Column<decimal>(type: "numeric(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_registro_inicial_bandeira", x => x.cartao_id);
                    table.CheckConstraint("ck_registro_inicial_bandeira_limite", "limite_utilizado >= 0");
                    table.ForeignKey(
                        name: "fk_registro_inicial_bandeira_cartoes",
                        column: x => x.cartao_id,
                        principalSchema: "cartoes",
                        principalTable: "cartoes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // 2. Dados: cópia do limite, pendente de registro e o consumo para o primeiro registro.
            migrationBuilder.Sql(SqlCartoes.Ler("Procedures/MigrarCartoesParaBandeira.sql"));

            // 3. Só então sai o limite utilizado e os padrões provisórios.
            migrationBuilder.DropColumn(name: "limite_utilizado", schema: "cartoes", table: "cartoes");
            migrationBuilder.AlterColumn<string>(
                name: "estado", schema: "cartoes", table: "cartoes", type: "character varying(20)", maxLength: 20, nullable: false,
                oldClrType: typeof(string), oldType: "character varying(20)", oldMaxLength: 20, oldDefaultValue: "PendenteRegistro");
            migrationBuilder.AlterColumn<decimal>(
                name: "limite_disponivel_informado", schema: "cartoes", table: "cartoes", type: "numeric(18,2)", nullable: false,
                oldClrType: typeof(decimal), oldType: "numeric(18,2)", oldDefaultValue: 0m);
            migrationBuilder.AlterColumn<long>(
                name: "versao_limite", schema: "cartoes", table: "cartoes", type: "bigint", nullable: false,
                oldClrType: typeof(long), oldType: "bigint", oldDefaultValue: 0L);

            // 4. Índices e checks de coerência.
            migrationBuilder.CreateIndex(
                name: "ix_faturas_inadimplencia_a_avisar", schema: "cartoes", table: "faturas", column: "vencimento",
                filter: "paga_em IS NULL AND inadimplencia_avisada_em IS NULL AND liberada_em IS NOT NULL");
            migrationBuilder.CreateIndex(
                name: "ix_cartoes_pendentes", schema: "cartoes", table: "cartoes", column: "criado_em", filter: "estado = 'PendenteRegistro'");
            migrationBuilder.CreateIndex(
                name: "ux_cartoes_cartao_bandeira_id", schema: "cartoes", table: "cartoes", column: "cartao_bandeira_id", unique: true,
                filter: "cartao_bandeira_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cartoes_estado", schema: "cartoes", table: "cartoes", sql: "estado IN ('PendenteRegistro', 'Ativo')");
            migrationBuilder.AddCheckConstraint(
                name: "ck_cartoes_limite", schema: "cartoes", table: "cartoes", sql: "limite_total > 0");
            migrationBuilder.AddCheckConstraint(
                name: "ck_cartoes_registro_coerente", schema: "cartoes", table: "cartoes",
                sql: "(estado = 'Ativo') = (registrado_em IS NOT NULL) AND (estado = 'Ativo') = (cartao_bandeira_id IS NOT NULL)");
            migrationBuilder.AddCheckConstraint(
                name: "ck_cartoes_versao_limite", schema: "cartoes", table: "cartoes", sql: "versao_limite >= 0");
            migrationBuilder.AddCheckConstraint(
                name: "ck_autorizacoes_cartao_bandeira_coerente", schema: "cartoes", table: "autorizacoes_cartao",
                sql: "(autorizacao_bandeira_id IS NULL OR resultado = 'Aprovada') AND (resultado <> 'Aprovada' OR origem_decisao = 'Banco' OR autorizacao_bandeira_id IS NOT NULL) AND (codigo_recusa_bandeira IS NULL) = (motivo IS DISTINCT FROM 'RecusadaPelaBandeira')");
            migrationBuilder.AddCheckConstraint(
                name: "ck_autorizacoes_cartao_motivo", schema: "cartoes", table: "autorizacoes_cartao",
                sql: "motivo IN ('CartaoNaoAutorizado', 'FaturaVencida', 'LimiteInsuficiente', 'CartaoPendenteRegistro', 'ServicoPagamentoIndisponivel', 'CartaoBloqueado', 'RecusadaPelaBandeira')");
            migrationBuilder.AddCheckConstraint(
                name: "ck_autorizacoes_cartao_origem", schema: "cartoes", table: "autorizacoes_cartao", sql: "origem_decisao IN ('Banco', 'Bandeira')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_autorizacoes_cartao_origem", schema: "cartoes", table: "autorizacoes_cartao");
            migrationBuilder.DropCheckConstraint(name: "ck_autorizacoes_cartao_motivo", schema: "cartoes", table: "autorizacoes_cartao");
            migrationBuilder.DropCheckConstraint(name: "ck_autorizacoes_cartao_bandeira_coerente", schema: "cartoes", table: "autorizacoes_cartao");
            migrationBuilder.DropCheckConstraint(name: "ck_cartoes_versao_limite", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropCheckConstraint(name: "ck_cartoes_registro_coerente", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropCheckConstraint(name: "ck_cartoes_limite", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropCheckConstraint(name: "ck_cartoes_estado", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropIndex(name: "ux_cartoes_cartao_bandeira_id", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropIndex(name: "ix_cartoes_pendentes", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropIndex(name: "ix_faturas_inadimplencia_a_avisar", schema: "cartoes", table: "faturas");

            // O consumo volta a ser a diferença entre o total e a cópia (só faz sentido antes de qualquer compra decidida
            // pela bandeira); o histórico de autorizações não é reescrito.
            migrationBuilder.AddColumn<decimal>(
                name: "limite_utilizado", schema: "cartoes", table: "cartoes", type: "numeric(18,2)", nullable: false, defaultValue: 0m);
            migrationBuilder.DropTable(name: "registro_inicial_bandeira", schema: "cartoes");

            migrationBuilder.DropColumn(name: "inadimplencia_avisada_em", schema: "cartoes", table: "faturas");
            migrationBuilder.DropColumn(name: "cartao_bandeira_id", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropColumn(name: "estado", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropColumn(name: "registrado_em", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropColumn(name: "versao_limite", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropColumn(name: "limite_disponivel_informado", schema: "cartoes", table: "cartoes");
            migrationBuilder.DropColumn(name: "autorizacao_bandeira_id", schema: "cartoes", table: "autorizacoes_cartao");
            migrationBuilder.DropColumn(name: "codigo_recusa_bandeira", schema: "cartoes", table: "autorizacoes_cartao");
            migrationBuilder.DropColumn(name: "origem_decisao", schema: "cartoes", table: "autorizacoes_cartao");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cartoes_limite", schema: "cartoes", table: "cartoes", sql: "limite_total > 0 AND limite_utilizado BETWEEN 0 AND limite_total");
            migrationBuilder.AddCheckConstraint(
                name: "ck_autorizacoes_cartao_motivo", schema: "cartoes", table: "autorizacoes_cartao",
                sql: "motivo IN ('CartaoNaoAutorizado', 'FaturaVencida', 'LimiteInsuficiente')");
        }
    }
}
