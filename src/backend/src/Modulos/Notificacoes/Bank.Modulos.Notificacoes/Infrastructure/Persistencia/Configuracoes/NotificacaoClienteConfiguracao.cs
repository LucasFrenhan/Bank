using Bank.Modulos.Notificacoes.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bank.Modulos.Notificacoes.Infrastructure.Persistencia.Configuracoes;

/// <summary>
/// Tabela <c>notificacoes_cliente</c> (specs/028-notificacoes-clientes, data-model §1; research R2, R10). O tipo é gravado
/// com o nome do valor. Índices: idempotência por evento, destinatário e tipo; lista e total por usuário; contagem de não
/// lidas; limpeza da retenção.
/// </summary>
internal sealed class NotificacaoClienteConfiguracao : IEntityTypeConfiguration<NotificacaoCliente>
{
    public const string IndiceEvento = "ux_notificacoes_cliente_evento";
    public const string IndiceUsuarioCriado = "ix_notificacoes_cliente_usuario_criado";
    public const string IndiceNaoLidas = "ix_notificacoes_cliente_nao_lidas";
    public const string IndiceCriado = "ix_notificacoes_cliente_criado";

    public void Configure(EntityTypeBuilder<NotificacaoCliente> builder)
    {
        builder.ToTable("notificacoes_cliente");

        builder.HasKey(n => n.Id).HasName("pk_notificacoes_cliente");

        builder.Property(n => n.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(n => n.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(n => n.Tipo).HasColumnName("tipo").HasConversion<string>().HasMaxLength(NotificacaoCliente.TamanhoMaximoTipo).IsRequired();
        builder.Property(n => n.Titulo).HasColumnName("titulo").HasMaxLength(NotificacaoCliente.TamanhoMaximoTitulo).IsRequired();
        builder.Property(n => n.Mensagem).HasColumnName("mensagem").HasMaxLength(NotificacaoCliente.TamanhoMaximoMensagem).IsRequired();
        builder.Property(n => n.RecursoTipo).HasColumnName("recurso_tipo").HasMaxLength(NotificacaoCliente.TamanhoMaximoRecursoTipo).IsRequired();
        builder.Property(n => n.RecursoId).HasColumnName("recurso_id").IsRequired();
        builder.Property(n => n.EventoId).HasColumnName("evento_id").IsRequired();
        builder.Property(n => n.CriadoEm).HasColumnName("criado_em").IsRequired();
        builder.Property(n => n.LidaEm).HasColumnName("lida_em");

        builder.HasIndex(n => new { n.EventoId, n.UsuarioId, n.Tipo }).IsUnique().HasDatabaseName(IndiceEvento);
        builder.HasIndex(n => new { n.UsuarioId, n.CriadoEm, n.Id }).IsDescending(false, true, true).HasDatabaseName(IndiceUsuarioCriado);
        builder.HasIndex(n => n.UsuarioId).HasFilter("lida_em IS NULL").HasDatabaseName(IndiceNaoLidas);
        builder.HasIndex(n => n.CriadoEm).HasDatabaseName(IndiceCriado);
    }
}
