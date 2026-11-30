using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Notificacoes.Infrastructure.Persistencia.Migrations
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
                name: "notificacoes");

            migrationBuilder.CreateTable(
                name: "notificacoes_auditoria",
                schema: "notificacoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    evento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_destino_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    canal = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    mensagem = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notificacoes_auditoria", x => x.id);
                    table.CheckConstraint("ck_notificacoes_auditoria_canal", "canal IN ('simulado')");
                    table.CheckConstraint("ck_notificacoes_auditoria_tipo", "tipo IN ('comprovante_envio', 'aviso_credito', 'comprovante_cobranca', 'cobranca_paga')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_notificacoes_auditoria_usuario_destino_id",
                schema: "notificacoes",
                table: "notificacoes_auditoria",
                column: "usuario_destino_id");

            migrationBuilder.CreateIndex(
                name: "ux_notificacoes_auditoria_evento_tipo",
                schema: "notificacoes",
                table: "notificacoes_auditoria",
                columns: new[] { "evento_id", "tipo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notificacoes_auditoria",
                schema: "notificacoes");
        }
    }
}
