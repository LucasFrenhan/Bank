using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia.Configuracoes;

/// <summary>Tabela <c>avisos_estorno</c> (specs/027-pagamento-parcial-estorno, research R6; data-model §1).</summary>
internal sealed class AvisoEstornoConfiguracao : IEntityTypeConfiguration<AvisoEstorno>
{
    public const string ChavePrimaria = "pk_avisos_estorno";

    public void Configure(EntityTypeBuilder<AvisoEstorno> builder)
    {
        builder.ToTable("avisos_estorno", tabela =>
        {
            tabela.HasCheckConstraint("ck_avisos_estorno_tipo", "tipo IN ('estorno-aprovado', 'estorno-recusado')");
            tabela.HasCheckConstraint("ck_avisos_estorno_resultado", "resultado IN ('Aplicado', 'Ignorado', 'CompraDesconhecida')");
        });

        builder.HasKey(a => a.AvisoId).HasName(ChavePrimaria);

        builder.Property(a => a.AvisoId).HasColumnName("aviso_id").ValueGeneratedNever();
        builder.Property(a => a.Tipo).HasColumnName("tipo").HasMaxLength(30).IsRequired();
        builder.Property(a => a.AutorizacaoBandeiraId).HasColumnName("autorizacao_bandeira_id").IsRequired();
        builder.Property(a => a.EstornoBandeiraId).HasColumnName("estorno_bandeira_id").IsRequired();
        builder.Property(a => a.Resultado).HasColumnName("resultado").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.RecebidoEm).HasColumnName("recebido_em").IsRequired();
    }
}
