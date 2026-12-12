using Bank.Modulos.Cobrancas.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Configuracoes;

/// <summary>Tabela <c>estornos_cobranca</c> (specs/027-pagamento-parcial-estorno, data-model §2; research R8).</summary>
internal sealed class EstornoCobrancaConfiguracao : IEntityTypeConfiguration<EstornoCobranca>
{
    public void Configure(EntityTypeBuilder<EstornoCobranca> builder)
    {
        builder.ToTable("estornos_cobranca", tabela =>
        {
            tabela.HasCheckConstraint("ck_estornos_cobranca_forma",
                "(forma = 'RecebivelSuspenso' AND origem_debito IS NULL AND origem_devolucao IS NULL) OR (forma = 'DebitoCarteira' AND origem_debito IS NOT NULL AND valor > 0)");
            tabela.HasCheckConstraint("ck_estornos_cobranca_valor", "valor >= 0 AND (origem_debito_tardio IS NULL OR valor > 0)");
        });

        builder.HasKey(e => e.EstornoId).HasName("pk_estornos_cobranca");

        builder.Property(e => e.EstornoId).HasColumnName("estorno_id").ValueGeneratedNever();
        builder.Property(e => e.CobrancaId).HasColumnName("cobranca_id").IsRequired();
        builder.Property(e => e.RecebivelId).HasColumnName("recebivel_id").IsRequired();
        builder.Property(e => e.Forma).HasColumnName("forma").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(e => e.Valor).HasColumnName("valor").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(e => e.OrigemDebito).HasColumnName("origem_debito");
        builder.Property(e => e.OrigemDevolucao).HasColumnName("origem_devolucao");
        builder.Property(e => e.OrigemDebitoTardio).HasColumnName("origem_debito_tardio");
        builder.Property(e => e.CriadoEm).HasColumnName("criado_em").IsRequired();
        builder.Property(e => e.ConcluidoEm).HasColumnName("concluido_em");

        builder.HasIndex(e => e.CobrancaId).HasDatabaseName("ix_estornos_cobranca_cobranca_id");
        builder.HasIndex(e => e.RecebivelId).HasDatabaseName("ix_estornos_cobranca_recebivel_id");

        builder.HasOne<Cobranca>().WithMany().HasForeignKey(e => e.CobrancaId)
            .HasConstraintName("fk_estornos_cobranca_cobrancas").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Recebivel>().WithMany().HasForeignKey(e => e.RecebivelId)
            .HasConstraintName("fk_estornos_cobranca_recebiveis").OnDelete(DeleteBehavior.Restrict);
    }
}
