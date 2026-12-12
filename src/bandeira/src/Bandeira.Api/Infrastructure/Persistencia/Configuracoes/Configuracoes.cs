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

/// <summary>Tabela <c>estornos</c> (specs/027-pagamento-parcial-estorno, data-model §4).</summary>
internal sealed class EstornoBandeiraConfiguracao : IEntityTypeConfiguration<EstornoBandeira>
{
    public void Configure(EntityTypeBuilder<EstornoBandeira> builder)
    {
        builder.ToTable("estornos", t =>
        {
            t.HasCheckConstraint("ck_estornos_valor", "valor > 0");
            t.HasCheckConstraint("ck_estornos_origem", "origem IN ('Emissor', 'Operador')");
            t.HasCheckConstraint("ck_estornos_situacao", "situacao IN ('Pendente', 'Aprovado', 'Recusado')");
            t.HasCheckConstraint("ck_estornos_chave", "(origem = 'Emissor') = (chave_idempotencia IS NOT NULL)");
            t.HasCheckConstraint(
                "ck_estornos_decisao",
                "(situacao = 'Pendente' AND decidido_em IS NULL AND motivo IS NULL) "
                + "OR (situacao = 'Aprovado' AND decidido_em IS NOT NULL AND motivo IS NULL) "
                + "OR (situacao = 'Recusado' AND decidido_em IS NOT NULL AND motivo IS NOT NULL)");
        });
        builder.HasKey(e => e.Id).HasName("pk_estornos");
        builder.Property(e => e.Id).HasColumnName("id");
        builder.Property(e => e.AutorizacaoId).HasColumnName("autorizacao_id");
        builder.Property(e => e.CartaoId).HasColumnName("cartao_id");
        builder.Property(e => e.Emissor).HasColumnName("emissor").HasMaxLength(CartaoBandeira.TamanhoMaximoEmissor);
        builder.Property(e => e.Origem).HasColumnName("origem").HasMaxLength(10).HasConversion<string>();
        builder.Property(e => e.ChaveIdempotencia).HasColumnName("chave_idempotencia");
        builder.Property(e => e.Valor).HasColumnName("valor").HasPrecision(18, 2);
        builder.Property(e => e.Situacao).HasColumnName("situacao").HasMaxLength(10).HasConversion<string>();
        builder.Property(e => e.Motivo).HasColumnName("motivo").HasMaxLength(EstornoBandeira.TamanhoMaximoMotivo);
        builder.Property(e => e.CriadoEm).HasColumnName("criado_em");
        builder.Property(e => e.DecididoEm).HasColumnName("decidido_em");
        builder.Ignore(e => e.Ativo);

        builder.HasIndex(e => e.AutorizacaoId).IsUnique().HasDatabaseName("ux_estornos_autorizacao_ativo")
            .HasFilter("situacao IN ('Pendente', 'Aprovado')");
        builder.HasIndex(e => new { e.Emissor, e.ChaveIdempotencia }).IsUnique().HasDatabaseName("ux_estornos_emissor_chave")
            .HasFilter("chave_idempotencia IS NOT NULL");
        builder.HasIndex(e => e.CriadoEm).HasDatabaseName("ix_estornos_pendentes").HasFilter("situacao = 'Pendente'");
        builder.HasOne<AutorizacaoBandeira>().WithMany().HasForeignKey(e => e.AutorizacaoId)
            .HasConstraintName("fk_estornos_autorizacao").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CartaoBandeira>().WithMany().HasForeignKey(e => e.CartaoId)
            .HasConstraintName("fk_estornos_cartao").OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Tabela <c>avisos_estorno</c> (data-model §4): um por estorno, até o emissor confirmar.</summary>
internal sealed class AvisoEstornoConfiguracao : IEntityTypeConfiguration<AvisoEstorno>
{
    public void Configure(EntityTypeBuilder<AvisoEstorno> builder)
    {
        builder.ToTable("avisos_estorno");
        builder.HasKey(a => a.Id).HasName("pk_avisos_estorno");
        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.EstornoId).HasColumnName("estorno_id");
        builder.Property(a => a.CriadoEm).HasColumnName("criado_em");
        builder.Property(a => a.RecebidoEm).HasColumnName("recebido_em");
        builder.HasIndex(a => a.EstornoId).IsUnique().HasDatabaseName("ux_avisos_estorno_estorno_id");
        builder.HasIndex(a => a.CriadoEm).HasDatabaseName("ix_avisos_estorno_nao_recebidos").HasFilter("recebido_em IS NULL");
        builder.HasOne<EstornoBandeira>().WithMany().HasForeignKey(a => a.EstornoId)
            .HasConstraintName("fk_avisos_estorno_estorno").OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Tabela <c>liberacoes_limite</c> (data-model §4).</summary>
internal sealed class LiberacaoLimiteConfiguracao : IEntityTypeConfiguration<LiberacaoLimite>
{
    public void Configure(EntityTypeBuilder<LiberacaoLimite> builder)
    {
        builder.ToTable("liberacoes_limite", t => t.HasCheckConstraint("ck_liberacoes_limite_valor", "valor > 0"));
        builder.HasKey(l => new { l.CartaoId, l.LiberacaoId }).HasName("pk_liberacoes_limite");
        builder.Property(l => l.CartaoId).HasColumnName("cartao_id");
        builder.Property(l => l.LiberacaoId).HasColumnName("liberacao_id");
        builder.Property(l => l.Valor).HasColumnName("valor").HasPrecision(18, 2);
        builder.Property(l => l.RecebidaEm).HasColumnName("recebida_em");
        builder.HasOne<CartaoBandeira>().WithMany().HasForeignKey(l => l.CartaoId)
            .HasConstraintName("fk_liberacoes_limite_cartao").OnDelete(DeleteBehavior.Restrict);
    }
}
