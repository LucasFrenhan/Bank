using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Configuracoes;

/// <summary>
/// Tabela <c>cartoes</c> (specs/014-cartao-credito-cobrancas, data-model): um por usuário, sem número nem
/// CVV (FR-003, FR-008). O consumo do limite é da bandeira externa; aqui ficam o estado do registro e a cópia versionada
/// do disponível (specs/025-bandeira-externa, R6, R8; data-model §1).
/// </summary>
internal sealed class CartaoConfiguracao : IEntityTypeConfiguration<Cartao>
{
    public const string IndiceUsuario = "ux_cartoes_usuario_id";
    public const string IndiceImpressaoDigital = "ux_cartoes_impressao_digital";

    public void Configure(EntityTypeBuilder<Cartao> builder)
    {
        builder.ToTable("cartoes", tabela =>
        {
            tabela.HasCheckConstraint("ck_cartoes_limite", "limite_total > 0");
            tabela.HasCheckConstraint("ck_cartoes_estado", "estado IN ('PendenteRegistro', 'Ativo')");
            tabela.HasCheckConstraint("ck_cartoes_versao_limite", "versao_limite >= 0");
            tabela.HasCheckConstraint("ck_cartoes_registro_coerente",
                "(estado = 'Ativo') = (registrado_em IS NOT NULL) AND (estado = 'Ativo') = (cartao_bandeira_id IS NOT NULL)");
            tabela.HasCheckConstraint("ck_cartoes_ultimos_digitos", "ultimos_digitos ~ '^[0-9]{4}$'");
            tabela.HasCheckConstraint("ck_cartoes_validade", "validade_mes BETWEEN 1 AND 12");
            tabela.HasCheckConstraint("ck_cartoes_variacao", $"variacao BETWEEN 0 AND {Cartao.MaximoVariacao}");
        });

        builder.HasKey(c => c.Id).HasName("pk_cartoes");

        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(c => c.CodigoBandeira).HasColumnName("codigo_bandeira").HasColumnType("char(3)").IsRequired();
        builder.Property(c => c.NomeImpresso).HasColumnName("nome_impresso").HasMaxLength(TitularIdentidade.TamanhoMaximoNome).IsRequired();
        builder.Property(c => c.UltimosDigitos).HasColumnName("ultimos_digitos").HasColumnType("char(4)").IsRequired();
        builder.Property(c => c.ValidadeAno).HasColumnName("validade_ano").IsRequired();
        builder.Property(c => c.ValidadeMes).HasColumnName("validade_mes").IsRequired();
        builder.Property(c => c.Variacao).HasColumnName("variacao").IsRequired();
        builder.Property(c => c.ImpressaoDigital).HasColumnName("impressao_digital").HasMaxLength(44).IsRequired();
        builder.Property(c => c.LimiteTotal).HasColumnName("limite_total").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(c => c.Estado).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(c => c.LimiteDisponivelInformado).HasColumnName("limite_disponivel_informado").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(c => c.VersaoLimite).HasColumnName("versao_limite").IsRequired();
        builder.Property(c => c.RegistradoEm).HasColumnName("registrado_em");
        builder.Property(c => c.CartaoBandeiraId).HasColumnName("cartao_bandeira_id");
        builder.Property(c => c.CriadoEm).HasColumnName("criado_em").IsRequired();
        builder.Ignore(c => c.Validade);

        builder.HasIndex(c => c.UsuarioId).IsUnique().HasDatabaseName(IndiceUsuario);
        builder.HasIndex(c => c.ImpressaoDigital).IsUnique().HasDatabaseName(IndiceImpressaoDigital);
        builder.HasIndex(c => c.CodigoBandeira).HasDatabaseName("ix_cartoes_codigo_bandeira");
        builder.HasIndex(c => c.CartaoBandeiraId).IsUnique().HasFilter("cartao_bandeira_id IS NOT NULL").HasDatabaseName("ux_cartoes_cartao_bandeira_id");
        builder.HasIndex(c => c.CriadoEm).HasFilter("estado = 'PendenteRegistro'").HasDatabaseName("ix_cartoes_pendentes");

        builder.HasOne<Bandeira>().WithMany().HasForeignKey(c => c.CodigoBandeira)
            .HasConstraintName("fk_cartoes_bandeiras").OnDelete(DeleteBehavior.Restrict);
    }
}
