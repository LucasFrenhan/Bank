using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Configuracoes;

/// <summary>
/// Tabela <c>registro_inicial_bandeira</c> (specs/025-bandeira-externa, FR-015; data-model §1): o consumo dos cartões
/// emitidos antes da spec, que vai no primeiro registro na bandeira e é apagado na ativação.
/// </summary>
internal sealed class RegistroInicialBandeiraConfiguracao : IEntityTypeConfiguration<RegistroInicialBandeira>
{
    public void Configure(EntityTypeBuilder<RegistroInicialBandeira> builder)
    {
        builder.ToTable("registro_inicial_bandeira", tabela =>
            tabela.HasCheckConstraint("ck_registro_inicial_bandeira_limite", "limite_utilizado >= 0"));

        builder.HasKey(r => r.CartaoId).HasName("pk_registro_inicial_bandeira");
        builder.Property(r => r.CartaoId).HasColumnName("cartao_id").ValueGeneratedNever();
        builder.Property(r => r.LimiteUtilizado).HasColumnName("limite_utilizado").HasColumnType("numeric(18,2)").IsRequired();

        builder.HasOne<Cartao>().WithOne().HasForeignKey<RegistroInicialBandeira>(r => r.CartaoId)
            .HasConstraintName("fk_registro_inicial_bandeira_cartoes").OnDelete(DeleteBehavior.Restrict);
    }
}
