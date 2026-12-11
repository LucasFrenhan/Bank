using Bandeira.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bandeira.Api.Infrastructure.Persistencia.Configuracoes;

/// <summary>Tabela <c>cartoes</c> (data-model §2).</summary>
internal sealed class CartaoBandeiraConfiguracao : IEntityTypeConfiguration<CartaoBandeira>
{
    public void Configure(EntityTypeBuilder<CartaoBandeira> builder)
    {
        builder.ToTable("cartoes", t =>
        {
            t.HasCheckConstraint("ck_cartoes_limite_total", "limite_total > 0");
            t.HasCheckConstraint("ck_cartoes_rede", "rede IN ('visa', 'mastercard')");
            t.HasCheckConstraint("ck_cartoes_estado", "estado IN ('Ativo', 'Bloqueado')");
            t.HasCheckConstraint("ck_cartoes_versao_limite", "versao_limite >= 1");
        });
        builder.HasKey(c => c.Id).HasName("pk_cartoes");
        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.Emissor).HasColumnName("emissor").HasMaxLength(CartaoBandeira.TamanhoMaximoEmissor);
        builder.Property(c => c.ChaveRegistro).HasColumnName("chave_registro");
        builder.Property(c => c.HashRequisicaoRegistro).HasColumnName("hash_requisicao_registro").HasMaxLength(64);
        builder.Property(c => c.ImpressaoNumero).HasColumnName("impressao_numero").HasMaxLength(64);
        builder.Property(c => c.UltimosDigitos).HasColumnName("ultimos_digitos").HasColumnType("char(4)");
        builder.Property(c => c.Rede).HasColumnName("rede").HasMaxLength(12)
            .HasConversion(r => r.Codigo(), codigo => Redes.DeCodigo(codigo)!.Value);
        builder.Property(c => c.Validade).HasColumnName("validade").HasColumnType("char(5)");
        builder.Property(c => c.LimiteTotal).HasColumnName("limite_total").HasPrecision(18, 2);
        builder.Property(c => c.LimiteUtilizado).HasColumnName("limite_utilizado").HasPrecision(18, 2);
        builder.Property(c => c.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>();
        builder.Property(c => c.VersaoLimite).HasColumnName("versao_limite");
        builder.Property(c => c.CriadoEm).HasColumnName("criado_em");
        builder.Ignore(c => c.LimiteDisponivel);
        builder.Ignore(c => c.Inadimplente);

        builder.HasIndex(c => new { c.Emissor, c.ChaveRegistro }).IsUnique().HasDatabaseName("ux_cartoes_emissor_chave_registro");
        builder.HasIndex(c => c.ImpressaoNumero).IsUnique().HasDatabaseName("ux_cartoes_impressao_numero");

        builder.HasMany(c => c.FaturasEmAtraso).WithOne().HasForeignKey(f => f.CartaoId)
            .HasConstraintName("fk_faturas_em_atraso_cartao").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.FaturasEmAtraso).HasField("_faturasEmAtraso").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>Tabela <c>autorizacoes</c> (data-model §2).</summary>
internal sealed class AutorizacaoBandeiraConfiguracao : IEntityTypeConfiguration<AutorizacaoBandeira>
{
    public void Configure(EntityTypeBuilder<AutorizacaoBandeira> builder)
    {
        builder.ToTable("autorizacoes", t =>
        {
            t.HasCheckConstraint("ck_autorizacoes_valor", "valor > 0");
            t.HasCheckConstraint("ck_autorizacoes_moeda", "moeda = 'BRL'");
            t.HasCheckConstraint("ck_autorizacoes_parcelas", "parcelas >= 1");
            t.HasCheckConstraint("ck_autorizacoes_resultado", "resultado IN ('Aprovada', 'Recusada')");
            t.HasCheckConstraint("ck_autorizacoes_estado", "estado IS NULL OR estado IN ('Reservada', 'Confirmada', 'Desfeita')");
            t.HasCheckConstraint(
                "ck_autorizacoes_coerencia",
                "(resultado = 'Aprovada' AND motivo IS NULL AND codigo_autorizacao IS NOT NULL AND estado IS NOT NULL AND reservada_ate IS NOT NULL AND cartao_id IS NOT NULL) "
                + "OR (resultado = 'Recusada' AND motivo IS NOT NULL AND codigo_autorizacao IS NULL AND estado IS NULL AND reservada_ate IS NULL)");
        });
        builder.HasKey(a => a.Id).HasName("pk_autorizacoes");
        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.CartaoId).HasColumnName("cartao_id");
        builder.Property(a => a.Emissor).HasColumnName("emissor").HasMaxLength(CartaoBandeira.TamanhoMaximoEmissor);
        builder.Property(a => a.ChaveIdempotencia).HasColumnName("chave_idempotencia");
        builder.Property(a => a.HashRequisicao).HasColumnName("hash_requisicao").HasMaxLength(64);
        builder.Property(a => a.Valor).HasColumnName("valor").HasPrecision(18, 2);
        builder.Property(a => a.Moeda).HasColumnName("moeda").HasColumnType("char(3)");
        builder.Property(a => a.Estabelecimento).HasColumnName("estabelecimento").HasMaxLength(AutorizacaoBandeira.TamanhoMaximoEstabelecimento);
        builder.Property(a => a.Parcelas).HasColumnName("parcelas");
        builder.Property(a => a.Resultado).HasColumnName("resultado").HasMaxLength(10).HasConversion<string>();
        builder.Property(a => a.Motivo).HasColumnName("motivo").HasMaxLength(30);
        builder.Property(a => a.CodigoAutorizacao).HasColumnName("codigo_autorizacao").HasColumnType("char(6)");
        builder.Property(a => a.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>();
        builder.Property(a => a.ReservadaAte).HasColumnName("reservada_ate");
        builder.Property(a => a.ConfirmadaEm).HasColumnName("confirmada_em");
        builder.Property(a => a.CriadaEm).HasColumnName("criada_em");

        builder.HasIndex(a => new { a.Emissor, a.ChaveIdempotencia }).IsUnique().HasDatabaseName("ux_autorizacoes_emissor_chave");
        builder.HasIndex(a => a.ReservadaAte).HasDatabaseName("ix_autorizacoes_reservadas")
            .HasFilter("estado = 'Reservada'");
        builder.HasOne<CartaoBandeira>().WithMany().HasForeignKey(a => a.CartaoId)
            .HasConstraintName("fk_autorizacoes_cartao").OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Tabela <c>faturas_em_atraso</c> (data-model §2).</summary>
internal sealed class FaturaEmAtrasoConfiguracao : IEntityTypeConfiguration<FaturaEmAtraso>
{
    public void Configure(EntityTypeBuilder<FaturaEmAtraso> builder)
    {
        builder.ToTable("faturas_em_atraso");
        builder.HasKey(f => new { f.CartaoId, f.FaturaId }).HasName("pk_faturas_em_atraso");
        builder.Property(f => f.CartaoId).HasColumnName("cartao_id");
        builder.Property(f => f.FaturaId).HasColumnName("fatura_id");
        builder.Property(f => f.AvisadaEm).HasColumnName("avisada_em");
    }
}

/// <summary>Tabela <c>pagamentos_fatura</c> (data-model §2).</summary>
internal sealed class PagamentoFaturaConfiguracao : IEntityTypeConfiguration<PagamentoFatura>
{
    public void Configure(EntityTypeBuilder<PagamentoFatura> builder)
    {
        builder.ToTable("pagamentos_fatura", t => t.HasCheckConstraint("ck_pagamentos_fatura_valor", "valor_liberado >= 0"));
        builder.HasKey(p => new { p.CartaoId, p.FaturaId }).HasName("pk_pagamentos_fatura");
        builder.Property(p => p.CartaoId).HasColumnName("cartao_id");
        builder.Property(p => p.FaturaId).HasColumnName("fatura_id");
        builder.Property(p => p.ValorLiberado).HasColumnName("valor_liberado").HasPrecision(18, 2);
        builder.Property(p => p.RecebidoEm).HasColumnName("recebido_em");
        builder.HasOne<CartaoBandeira>().WithMany().HasForeignKey(p => p.CartaoId)
            .HasConstraintName("fk_pagamentos_fatura_cartao").OnDelete(DeleteBehavior.Restrict);
    }
}
