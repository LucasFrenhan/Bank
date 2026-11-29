using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Remove as chaves estrangeiras das tabelas do núcleo antigo para usuarios (specs/018-modulo-identidade, FR-018,
    /// research R11). Colunas e índices continuam; usuarios, sessoes e credenciais_renovacao passam a ser do módulo
    /// Identidade e não são apagadas.
    /// </summary>
    public partial class RemoverDependenciasDeIdentidade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_autorizacoes_cartao_usuarios",
                table: "autorizacoes_cartao");

            migrationBuilder.DropForeignKey(
                name: "fk_carteiras_usuarios",
                table: "carteiras");

            migrationBuilder.DropForeignKey(
                name: "fk_cartoes_usuarios",
                table: "cartoes");

            migrationBuilder.DropForeignKey(
                name: "fk_cobrancas_usuarios_lojista",
                table: "cobrancas");

            migrationBuilder.DropForeignKey(
                name: "fk_cobrancas_usuarios_pagador",
                table: "cobrancas");

            migrationBuilder.DropForeignKey(
                name: "fk_notificacoes_auditoria_usuarios_usuario_destino_id",
                table: "notificacoes_auditoria");

            migrationBuilder.DropForeignKey(
                name: "fk_recebiveis_usuarios",
                table: "recebiveis");

            // As tabelas usuarios, sessoes e credenciais_renovacao continuam no banco e passam a ser do módulo Identidade;
            // a migration MoverParaSchemaIdentidade, do módulo, as leva para o schema identidade (research R11).
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Só as chaves estrangeiras voltam: as tabelas nunca saíram do banco.
            migrationBuilder.AddForeignKey(
                name: "fk_autorizacoes_cartao_usuarios",
                table: "autorizacoes_cartao",
                column: "pagador_usuario_id",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_carteiras_usuarios",
                table: "carteiras",
                column: "usuario_id",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_cartoes_usuarios",
                table: "cartoes",
                column: "usuario_id",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_cobrancas_usuarios_lojista",
                table: "cobrancas",
                column: "lojista_usuario_id",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_cobrancas_usuarios_pagador",
                table: "cobrancas",
                column: "pagador_usuario_id",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_notificacoes_auditoria_usuarios_usuario_destino_id",
                table: "notificacoes_auditoria",
                column: "usuario_destino_id",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_recebiveis_usuarios",
                table: "recebiveis",
                column: "lojista_usuario_id",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
