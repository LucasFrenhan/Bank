using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Configuracoes;

/// <summary>Tabela <c>faturas</c> (specs/014-cartao-credito-cobrancas, data-model; FR-024 a FR-028a).</summary>
internal sealed class FaturaConfiguracao : IEntityTypeConfiguration<Fatura>
{
    public const string IndiceChave = "ux_faturas_chave";

    /// <summary>No máximo uma fatura não paga por competência (specs/026-parcelamento-compras, FR-019; research R4).</summary>
    public const string IndiceNaoPagaPorCompetencia = "ux_faturas_nao_paga_por_competencia";

    public void Configure(EntityTypeBuilder<Fatura> builder)
    {
        builder.ToTable("faturas", tabela =>
        {
            tabela.HasCheckConstraint("ck_faturas_datas", "inicio < fechamento AND fechamento < vencimento AND EXTRACT(DAY FROM competencia) = 1");
            tabela.HasCheckConstraint("ck_faturas_total", "total >= 0");
            tabela.HasCheckConstraint("ck_faturas_sequencia", "sequencia >= 1");
            // Adiantamento (specs/026-parcelamento-compras, R5): paga sem liberação, sem atraso nem juros.
            tabela.HasCheckConstraint("ck_faturas_pagamento_coerente",
                "num_nonnulls(paga_em, taxa_juros_mensal, dias_atraso, juros, valor_pago, chave_idempotencia) IN (0, 6) AND (paga_em IS NULL OR "
                + "((liberada_em IS NOT NULL OR (dias_atraso = 0 AND juros = 0)) AND dias_atraso >= 0 AND juros >= 0 AND valor_pago = total + juros))");
        });

        builder.HasKey(f => f.Id).HasName("pk_faturas");

        builder.Property(f => f.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(f => f.CartaoId).HasColumnName("cartao_id").IsRequired();
        builder.Property(f => f.Competencia).HasColumnName("competencia").IsRequired();
        builder.Property(f => f.Sequencia).HasColumnName("sequencia").HasDefaultValue((short)1).HasSentinel((short)0).IsRequired();
        builder.Property(f => f.Inicio).HasColumnName("inicio").IsRequired();
        builder.Property(f => f.Fechamento).HasColumnName("fechamento").IsRequired();
        builder.Property(f => f.Vencimento).HasColumnName("vencimento").IsRequired();
        builder.Property(f => f.Total).HasColumnName("total").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(f => f.LiberadaEm).HasColumnName("liberada_em");
        builder.Property(f => f.PagaEm).HasColumnName("paga_em");
        builder.Property(f => f.TaxaJurosMensal).HasColumnName("taxa_juros_mensal").HasColumnType("numeric(5,2)");
        builder.Property(f => f.DiasAtraso).HasColumnName("dias_atraso");
        builder.Property(f => f.Juros).HasColumnName("juros").HasColumnType("numeric(18,2)");
        builder.Property(f => f.ValorPago).HasColumnName("valor_pago").HasColumnType("numeric(18,2)");
        builder.Property(f => f.ChaveIdempotencia).HasColumnName("chave_idempotencia");
        builder.Property(f => f.InadimplenciaAvisadaEm).HasColumnName("inadimplencia_avisada_em");

        builder.HasIndex(f => new { f.CartaoId, f.Competencia, f.Sequencia }).IsUnique().HasDatabaseName("ux_faturas_cartao_competencia_sequencia");
        builder.HasIndex(f => new { f.CartaoId, f.Competencia }).IsUnique().HasFilter("paga_em IS NULL").HasDatabaseName(IndiceNaoPagaPorCompetencia);
        builder.HasIndex(f => new { f.CartaoId, f.ChaveIdempotencia }).IsUnique().HasFilter("chave_idempotencia IS NOT NULL").HasDatabaseName(IndiceChave);
        builder.HasIndex(f => f.Fechamento).HasFilter("liberada_em IS NULL AND paga_em IS NULL").HasDatabaseName("ix_faturas_nao_liberadas");
        builder.HasIndex(f => new { f.CartaoId, f.Vencimento }).HasFilter("liberada_em IS NOT NULL AND paga_em IS NULL").HasDatabaseName("ix_faturas_em_aberto");
        // Rotina diária: faturas vencidas ainda não avisadas à bandeira (specs/025-bandeira-externa, R7).
        builder.HasIndex(f => f.Vencimento)
            .HasFilter("paga_em IS NULL AND inadimplencia_avisada_em IS NULL AND liberada_em IS NOT NULL")
            .HasDatabaseName("ix_faturas_inadimplencia_a_avisar");

        builder.HasOne<Cartao>().WithMany().HasForeignKey(f => f.CartaoId)
            .HasConstraintName("fk_faturas_cartoes").OnDelete(DeleteBehavior.Restrict);
    }
}
