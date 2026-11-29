using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Fase 3 da origem do lançamento (specs/019-modulo-contas, US4; research R2): troca a restrição que exige as colunas
    /// antigas pelas restrições da origem (ck_lancamentos_origem e ck_lancamentos_tipo_origem), para o código parar de
    /// gravar as colunas antigas sem deixar a coerência sem garantia. O Down preenche as colunas antigas a partir da origem
    /// antes de recriar a restrição antiga.
    /// </summary>
    public partial class DeixarDeExigirColunasAntigasDeOrigem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_origem_coerente",
                table: "lancamentos");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_origem",
                table: "lancamentos",
                sql: "(tipo = 'Abertura') = (origem_id IS NULL) AND (tipo_origem IS NULL) = (origem_id IS NULL) AND (tipo = 'Transferencia') = (tipo_origem IS NOT DISTINCT FROM 'Transferencia') AND (tipo = 'PagamentoFatura') = (tipo_origem IS NOT DISTINCT FROM 'Fatura') AND (tipo IN ('LiquidacaoRecebivel', 'AntecipacaoRecebivel')) = (tipo_origem IS NOT DISTINCT FROM 'Recebivel')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_tipo_origem",
                table: "lancamentos",
                sql: "tipo_origem IS NULL OR tipo_origem IN ('Transferencia', 'Fatura', 'Recebivel')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_origem",
                table: "lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_tipo_origem",
                table: "lancamentos");

            migrationBuilder.Sql(SqlEmbutido.Ler("Migracoes/PreencherColunasAntigasDeOrigem.sql"));

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_origem_coerente",
                table: "lancamentos",
                sql: "(tipo = 'Transferencia') = (transferencia_id IS NOT NULL) AND (tipo = 'PagamentoFatura') = (fatura_id IS NOT NULL) AND (tipo IN ('LiquidacaoRecebivel', 'AntecipacaoRecebivel')) = (recebivel_id IS NOT NULL)");
        }
    }
}
