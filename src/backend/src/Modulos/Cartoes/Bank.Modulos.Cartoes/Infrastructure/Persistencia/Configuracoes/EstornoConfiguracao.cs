using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Configuracoes;

/// <summary>Tabela <c>estornos</c> (specs/027-pagamento-parcial-estorno, data-model §1; FR-014).</summary>
internal sealed class EstornoConfiguracao : IEntityTypeConfiguration<Estorno>
{
    /// <summary>Um só estorno aguardando ou aprovado por compra (FR-014).</summary>
    public const string IndiceAtivoPorCompra = "ux_estornos_ativo_por_compra";

    public const string IndiceChave = "ux_estornos_compra_chave";

    public void Configure(EntityTypeBuilder<Estorno> builder)
    {
        builder.ToTable("estornos", tabela =>
        {
            tabela.HasCheckConstraint("ck_estornos_valor", "valor > 0");
            tabela.HasCheckConstraint("ck_estornos_origem",
                "(origem = 'Cobrador' AND chave_idempotencia IS NOT NULL) OR (origem = 'Bandeira' AND chave_idempotencia IS NULL AND estorno_bandeira_id IS NOT NULL)");
            tabela.HasCheckConstraint("ck_estornos_decisao",
                "(estado = 'AguardandoBandeira') = (decidido_em IS NULL) AND (motivo IS NULL OR estado = 'Recusado') AND (estado <> 'Recusado' OR motivo IS NOT NULL)");
            tabela.HasCheckConstraint("ck_estornos_envio", "(estorno_bandeira_id IS NULL) = (enviado_em IS NULL)");
        });

        builder.HasKey(e => e.Id).HasName("pk_estornos");

        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(e => e.CompraId).HasColumnName("compra_id").IsRequired();
        builder.Property(e => e.CartaoId).HasColumnName("cartao_id").IsRequired();
        builder.Property(e => e.CobrancaId).HasColumnName("cobranca_id").IsRequired();
        builder.Property(e => e.Origem).HasColumnName("origem").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(e => e.Estado).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(e => e.ChaveIdempotencia).HasColumnName("chave_idempotencia");
        builder.Property(e => e.EstornoBandeiraId).HasColumnName("estorno_bandeira_id");
        builder.Property(e => e.Valor).HasColumnName("valor").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(e => e.Motivo).HasColumnName("motivo").HasMaxLength(Estorno.TamanhoMaximoMotivo);
        builder.Property(e => e.SolicitadoEm).HasColumnName("solicitado_em").IsRequired();
        builder.Property(e => e.EnviadoEm).HasColumnName("enviado_em");
        builder.Property(e => e.DecididoEm).HasColumnName("decidido_em");

        builder.HasIndex(e => e.CompraId).IsUnique()
            .HasFilter("estado IN ('AguardandoBandeira', 'Aprovado')").HasDatabaseName(IndiceAtivoPorCompra);
        builder.HasIndex(e => new { e.CompraId, e.ChaveIdempotencia }).IsUnique().HasDatabaseName(IndiceChave);
        builder.HasIndex(e => e.EnviadoEm).HasFilter("estado = 'AguardandoBandeira'").HasDatabaseName("ix_estornos_aguardando");
        builder.HasIndex(e => e.CobrancaId).HasDatabaseName("ix_estornos_cobranca_id");
        builder.HasIndex(e => e.CartaoId).HasDatabaseName("ix_estornos_cartao_id");
        builder.HasIndex(e => e.EstornoBandeiraId).IsUnique().HasFilter("estorno_bandeira_id IS NOT NULL").HasDatabaseName("ux_estornos_estorno_bandeira_id");

        builder.HasOne<CompraCartao>().WithMany().HasForeignKey(e => e.CompraId)
            .HasConstraintName("fk_estornos_compras").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Cartao>().WithMany().HasForeignKey(e => e.CartaoId)
            .HasConstraintName("fk_estornos_cartoes").OnDelete(DeleteBehavior.Restrict);
    }
}
