using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Configuracoes;

/// <summary>
/// Tabela imutável <c>lancamentos_fatura</c> (specs/014-cartao-credito-cobrancas, FR-026): cada parcela de uma compra
/// é lançada no máximo uma vez (FR-023; specs/026-parcelamento-compras, research R2).
/// </summary>
internal sealed class LancamentoFaturaConfiguracao : IEntityTypeConfiguration<LancamentoFatura>
{
    public void Configure(EntityTypeBuilder<LancamentoFatura> builder)
    {
        builder.ToTable("lancamentos_fatura", tabela =>
        {
            // Tipos e vínculos (specs/027-pagamento-parcial-estorno, research R2, R3; data-model §1).
            tabela.HasCheckConstraint("ck_lancamentos_fatura_valor_por_tipo",
                "(tipo IN ('Estorno', 'CreditoEstorno') AND valor < 0) OR (tipo NOT IN ('Estorno', 'CreditoEstorno') AND valor > 0)");
            tabela.HasCheckConstraint("ck_lancamentos_fatura_tipo",
                "tipo IN ('Compra', 'SaldoAnterior', 'JurosSaldoAnterior', 'Estorno', 'CreditoEstorno', 'CreditoTransferido')");
            tabela.HasCheckConstraint("ck_lancamentos_fatura_vinculos",
                "(tipo IN ('SaldoAnterior', 'JurosSaldoAnterior')) = (compra_id IS NULL) "
                + "AND (tipo IN ('SaldoAnterior', 'JurosSaldoAnterior')) = (fatura_origem_id IS NOT NULL) "
                + "AND (tipo = 'JurosSaldoAnterior') = (taxa_percentual IS NOT NULL) "
                + "AND (tipo NOT IN ('Estorno', 'CreditoEstorno', 'CreditoTransferido') OR estorno_id IS NOT NULL) "
                + "AND (tipo <> 'CreditoTransferido' OR lancamento_origem_id IS NOT NULL)");
            tabela.HasCheckConstraint("ck_lancamentos_fatura_valor_juros", "valor_juros BETWEEN 0 AND abs(valor)");
            tabela.HasCheckConstraint("ck_lancamentos_fatura_parcela", "numero_parcela BETWEEN 1 AND quantidade_parcelas AND quantidade_parcelas <= 24");
        });

        builder.HasKey(l => l.Id).HasName("pk_lancamentos_fatura");

        builder.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(l => l.FaturaId).HasColumnName("fatura_id").IsRequired();
        builder.Property(l => l.Tipo).HasColumnName("tipo").HasConversion<string>().HasMaxLength(20)
            .HasDefaultValue(TipoLancamentoFatura.Compra).HasSentinel((TipoLancamentoFatura)0).IsRequired();
        builder.Property(l => l.CompraId).HasColumnName("compra_id");
        builder.Property(l => l.EstornoId).HasColumnName("estorno_id");
        builder.Property(l => l.FaturaOrigemId).HasColumnName("fatura_origem_id");
        builder.Property(l => l.LancamentoOrigemId).HasColumnName("lancamento_origem_id");
        builder.Property(l => l.TaxaPercentual).HasColumnName("taxa_percentual").HasColumnType("numeric(5,2)");
        builder.Property(l => l.ValorJuros).HasColumnName("valor_juros").HasColumnType("numeric(18,2)").HasDefaultValue(0m).HasSentinel(-1m).IsRequired();
        builder.Property(l => l.Estabelecimento).HasColumnName("estabelecimento").HasMaxLength(TitularIdentidade.TamanhoMaximoNome).IsRequired();
        builder.Property(l => l.Descricao).HasColumnName("descricao").HasMaxLength(CompraCartao.TamanhoMaximoDescricao).IsRequired();
        builder.Property(l => l.Valor).HasColumnName("valor").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(l => l.NumeroParcela).HasColumnName("numero_parcela").HasDefaultValue((short)1).HasSentinel((short)0).IsRequired();
        builder.Property(l => l.QuantidadeParcelas).HasColumnName("quantidade_parcelas").HasDefaultValue((short)1).HasSentinel((short)0).IsRequired();
        builder.Property(l => l.DataCompra).HasColumnName("data_compra").IsRequired();
        builder.Property(l => l.LancadoEm).HasColumnName("lancado_em").IsRequired();

        builder.HasIndex(l => new { l.CompraId, l.NumeroParcela }).IsUnique().HasFilter("tipo = 'Compra'").HasDatabaseName("ux_lancamentos_fatura_compra_parcela");
        // Cada parcela é estornada uma vez (specs/027-pagamento-parcial-estorno, data-model §1).
        builder.HasIndex(l => new { l.EstornoId, l.NumeroParcela }).IsUnique()
            .HasFilter("tipo IN ('Estorno', 'CreditoEstorno') AND lancamento_origem_id IS NULL").HasDatabaseName("ux_lancamentos_fatura_estorno_parcela");
        builder.HasIndex(l => new { l.LancamentoOrigemId, l.Tipo }).IsUnique().HasDatabaseName("ux_lancamentos_fatura_lancamento_origem_tipo");
        builder.HasIndex(l => new { l.FaturaOrigemId, l.Tipo }).IsUnique().HasDatabaseName("ux_lancamentos_fatura_fatura_origem_tipo");
        builder.HasIndex(l => l.FaturaId).HasDatabaseName("ix_lancamentos_fatura_fatura_id");

        builder.HasOne<Fatura>().WithMany().HasForeignKey(l => l.FaturaId)
            .HasConstraintName("fk_lancamentos_fatura_faturas").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CompraCartao>().WithMany().HasForeignKey(l => l.CompraId)
            .HasConstraintName("fk_lancamentos_fatura_compras").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Fatura>().WithMany().HasForeignKey(l => l.FaturaOrigemId)
            .HasConstraintName("fk_lancamentos_fatura_fatura_origem").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LancamentoFatura>().WithMany().HasForeignKey(l => l.LancamentoOrigemId)
            .HasConstraintName("fk_lancamentos_fatura_lancamento_origem").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Estorno>().WithMany().HasForeignKey(l => l.EstornoId)
            .HasConstraintName("fk_lancamentos_fatura_estornos").OnDelete(DeleteBehavior.Restrict);
    }
}
