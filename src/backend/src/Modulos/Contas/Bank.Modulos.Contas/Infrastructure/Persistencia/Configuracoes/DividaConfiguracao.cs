using Bank.Modulos.Contas.Domain.Carteiras;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bank.Modulos.Contas.Infrastructure.Persistencia.Configuracoes;

/// <summary>Tabela <c>dividas</c> (specs/027-pagamento-parcial-estorno, data-model §3; research R9).</summary>
internal sealed class DividaConfiguracao : IEntityTypeConfiguration<Divida>
{
    public const string IndiceOrigem = "ux_dividas_origem";

    public void Configure(EntityTypeBuilder<Divida> builder)
    {
        builder.ToTable("dividas", tabela =>
        {
            tabela.HasCheckConstraint("ck_dividas_valores", "valor_original > 0 AND valor_restante >= 0 AND valor_restante <= valor_original");
            tabela.HasCheckConstraint("ck_dividas_quitada", "(valor_restante = 0) = (quitada_em IS NOT NULL)");
            tabela.HasCheckConstraint("ck_dividas_tipo_origem", "tipo_origem IN ('Estorno')");
        });

        builder.HasKey(d => d.Id).HasName("pk_dividas");
        builder.Property(d => d.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(d => d.CarteiraId).HasColumnName("carteira_id").IsRequired();
        builder.Property(d => d.TipoOrigem).HasColumnName("tipo_origem").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(d => d.OrigemId).HasColumnName("origem_id").IsRequired();
        builder.Property(d => d.ValorOriginal).HasColumnName("valor_original").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(d => d.ValorRestante).HasColumnName("valor_restante").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(d => d.CriadaEm).HasColumnName("criada_em").IsRequired();
        builder.Property(d => d.QuitadaEm).HasColumnName("quitada_em");
        builder.Ignore(d => d.Quitada);

        builder.HasIndex(d => new { d.TipoOrigem, d.OrigemId }).IsUnique().HasDatabaseName(IndiceOrigem);
        builder.HasIndex(d => new { d.CarteiraId, d.CriadaEm }).HasFilter("quitada_em IS NULL").HasDatabaseName("ix_dividas_abertas");
        builder.HasOne<Carteira>().WithMany().HasForeignKey(d => d.CarteiraId)
            .HasConstraintName("fk_dividas_carteiras").OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Tabela <c>pagamentos_divida</c> (imutável; data-model §3).</summary>
internal sealed class PagamentoDividaConfiguracao : IEntityTypeConfiguration<PagamentoDivida>
{
    public void Configure(EntityTypeBuilder<PagamentoDivida> builder)
    {
        builder.ToTable("pagamentos_divida", tabela => tabela.HasCheckConstraint("ck_pagamentos_divida_valor", "valor > 0"));

        builder.HasKey(p => p.Id).HasName("pk_pagamentos_divida");
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.DividaId).HasColumnName("divida_id").IsRequired();
        builder.Property(p => p.Valor).HasColumnName("valor").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(p => p.PagoEm).HasColumnName("pago_em").IsRequired();

        builder.HasIndex(p => p.DividaId).HasDatabaseName("ix_pagamentos_divida_divida_id");
        builder.HasOne<Divida>().WithMany().HasForeignKey(p => p.DividaId)
            .HasConstraintName("fk_pagamentos_divida_dividas").OnDelete(DeleteBehavior.Restrict);
    }
}
