using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Fase 1 da origem do lançamento, expandir (specs/019-modulo-contas, US4; research R2 e R3): colunas tipo_origem e
    /// origem_id, ainda anuláveis; origem preenchida a partir das colunas antigas, com o trigger de imutabilidade desligado
    /// só dentro do arquivo .sql; depois, a unicidade por origem e direção. As colunas antigas e as chaves continuam.
    /// </summary>
    public partial class AdicionarOrigemAosLancamentos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "origem_id",
                table: "lancamentos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo_origem",
                table: "lancamentos",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.Sql(SqlEmbutido.Ler("Migracoes/PreencherOrigemDosLancamentos.sql"));

            migrationBuilder.CreateIndex(
                name: "ux_lancamentos_origem",
                table: "lancamentos",
                columns: new[] { "tipo_origem", "origem_id", "direcao" },
                unique: true,
                filter: "origem_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_lancamentos_origem",
                table: "lancamentos");

            migrationBuilder.DropColumn(
                name: "origem_id",
                table: "lancamentos");

            migrationBuilder.DropColumn(
                name: "tipo_origem",
                table: "lancamentos");
        }
    }
}
