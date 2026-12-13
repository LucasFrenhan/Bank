using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bank.Modulos.Notificacoes.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// Notificações ao cliente (specs/028-notificacoes-clientes, data-model §1; research R2, R10): tabela
    /// <c>notificacoes_cliente</c> com os índices de idempotência, lista, não lidas e retenção. Sem preenchimento de dados.
    /// </summary>
    internal partial class NotificacoesCliente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notificacoes_cliente",
                schema: "notificacoes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    titulo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    mensagem = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    recurso_tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recurso_id = table.Column<Guid>(type: "uuid", nullable: false),
                    evento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lida_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notificacoes_cliente", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notificacoes_cliente_criado",
                schema: "notificacoes",
                table: "notificacoes_cliente",
                column: "criado_em");

            migrationBuilder.CreateIndex(
                name: "ix_notificacoes_cliente_nao_lidas",
                schema: "notificacoes",
                table: "notificacoes_cliente",
                column: "usuario_id",
                filter: "lida_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_notificacoes_cliente_usuario_criado",
                schema: "notificacoes",
                table: "notificacoes_cliente",
                columns: new[] { "usuario_id", "criado_em", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ux_notificacoes_cliente_evento",
                schema: "notificacoes",
                table: "notificacoes_cliente",
                columns: new[] { "evento_id", "usuario_id", "tipo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notificacoes_cliente",
                schema: "notificacoes");
        }
    }
}
