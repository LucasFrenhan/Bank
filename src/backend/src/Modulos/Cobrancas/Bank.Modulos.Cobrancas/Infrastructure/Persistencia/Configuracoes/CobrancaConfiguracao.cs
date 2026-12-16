using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Configuracoes;

/// <summary>Tabela <c>cobrancas</c> (specs/014-cartao-credito-cobrancas, data-model; FR-009 a FR-013) e o código curto (specs/015, FR-009a).</summary>
internal sealed class CobrancaConfiguracao : IEntityTypeConfiguration<Cobranca>
{
    /// <summary>Código de autorização da bandeira, copiado da decisão de Cartões (6 caracteres; specs/021-modulo-cartoes, research R7).</summary>
    private const int TamanhoCodigoAutorizacao = 6;

    public const string IndiceCodigo = "ux_cobrancas_codigo";

    public void Configure(EntityTypeBuilder<Cobranca> builder)
    {
        builder.ToTable("cobrancas", tabela =>
        {
            tabela.HasCheckConstraint("ck_cobrancas_valor_positivo", "valor > 0");
            tabela.HasCheckConstraint("ck_cobrancas_codigo", "codigo ~ '^[2-9A-HJKMNP-TV-Z]{8}$'");
            tabela.HasCheckConstraint("ck_cobrancas_status", "status IN ('Pendente', 'Paga', 'Cancelada', 'Recusada', 'Expirada')");
            tabela.HasCheckConstraint("ck_cobrancas_paga_coerente",
                "num_nonnulls(pagador_usuario_id, codigo_bandeira, ultimos_digitos_cartao, codigo_autorizacao, paga_em) = CASE status WHEN 'Paga' THEN 5 ELSE 0 END");
            tabela.HasCheckConstraint("ck_cobrancas_cancelada_coerente", "(status = 'Cancelada') = (cancelada_em IS NOT NULL)");
            // Recusa pela destinatária, expiração e prazo só da direcionada (specs/030-cobrancas-recebidas, data-model §1). A paga e a
            // cancelada antes dessa spec ficaram sem prazo.
            tabela.HasCheckConstraint("ck_cobrancas_recusada_coerente", "(status = 'Recusada') = (recusada_em IS NOT NULL)");
            tabela.HasCheckConstraint("ck_cobrancas_expirada_coerente", "(status = 'Expirada') = (expirada_em IS NOT NULL)");
            tabela.HasCheckConstraint(
                "ck_cobrancas_validade",
                "CASE WHEN destinatario_usuario_id IS NULL THEN valida_ate IS NULL "
                + "ELSE valida_ate IS NOT NULL OR status IN ('Paga', 'Cancelada') END");
            tabela.HasCheckConstraint("ck_cobrancas_recusa_coerente", "(ultima_recusa_motivo IS NULL) = (ultima_recusa_em IS NULL)");
            // Motivos novos da bandeira externa (specs/025-bandeira-externa, R9) e as recusas locais da aprovação com o cartão da
            // destinatária (specs/028-notificacoes-clientes, contracts/contratos-publicos.md).
            tabela.HasCheckConstraint(
                "ck_cobrancas_recusa_motivo",
                "ultima_recusa_motivo IN ('CartaoNaoAutorizado', 'FaturaVencida', 'LimiteInsuficiente', 'CartaoPendenteRegistro', "
                + "'ServicoPagamentoIndisponivel', 'CartaoBloqueado', 'RecusadaPelaBandeira', 'SemCartao', 'CartaoVencido')");
            tabela.HasCheckConstraint("ck_cobrancas_ultimos_digitos", "ultimos_digitos_cartao ~ '^[0-9]{4}$'");
        });

        builder.HasKey(c => c.Id).HasName("pk_cobrancas");

        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.Codigo).HasColumnName("codigo").HasColumnType("char(8)").IsRequired()
            .HasConversion(c => c.Valor, valor => CodigoCobranca.Criar(valor)!);
        builder.Property(c => c.LojistaUsuarioId).HasColumnName("lojista_usuario_id").IsRequired();
        builder.Property(c => c.CarteiraDestinoId).HasColumnName("carteira_destino_id").IsRequired();
        builder.Property(c => c.Valor).HasColumnName("valor").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(c => c.Descricao).HasColumnName("descricao").HasMaxLength(Cobranca.TamanhoMaximoDescricao).IsRequired();
        builder.Property(c => c.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(c => c.PagadorUsuarioId).HasColumnName("pagador_usuario_id");
        builder.Property(c => c.CodigoBandeira).HasColumnName("codigo_bandeira").HasColumnType("char(3)");
        builder.Property(c => c.UltimosDigitosCartao).HasColumnName("ultimos_digitos_cartao").HasColumnType("char(4)");
        builder.Property(c => c.CodigoAutorizacao).HasColumnName("codigo_autorizacao").HasMaxLength(TamanhoCodigoAutorizacao);
        builder.Property(c => c.PagaEm).HasColumnName("paga_em");
        builder.Property(c => c.UltimaRecusaMotivo).HasColumnName("ultima_recusa_motivo").HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.UltimaRecusaEm).HasColumnName("ultima_recusa_em");
        builder.Property(c => c.CriadoEm).HasColumnName("criado_em").IsRequired();
        builder.Property(c => c.CanceladaEm).HasColumnName("cancelada_em");
        builder.Property(c => c.DestinatarioUsuarioId).HasColumnName("destinatario_usuario_id"); // specs/028-notificacoes-clientes
        builder.Property(c => c.ValidaAte).HasColumnName("valida_ate"); // specs/030-cobrancas-recebidas
        builder.Property(c => c.RecusadaEm).HasColumnName("recusada_em");
        builder.Property(c => c.ExpiradaEm).HasColumnName("expirada_em");
        builder.Ignore(c => c.Emissao);
        builder.Ignore(c => c.Encerramento);

        builder.HasIndex(c => new { c.LojistaUsuarioId, c.CriadoEm, c.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("ix_cobrancas_lojista");
        builder.HasIndex(c => c.Codigo).IsUnique().HasDatabaseName(IndiceCodigo);
        builder.HasIndex(c => c.CarteiraDestinoId).HasDatabaseName("ix_cobrancas_carteira_destino_id");
        builder.HasIndex(c => c.PagadorUsuarioId).HasDatabaseName("ix_cobrancas_pagador_usuario_id");
        builder.HasIndex(c => c.CodigoBandeira).HasDatabaseName("ix_cobrancas_codigo_bandeira");

        // Recebidas pela destinatária (specs/028-notificacoes-clientes, data-model §2; a lista é da #70).
        builder.HasIndex(c => new { c.DestinatarioUsuarioId, c.CriadoEm })
            .IsDescending(false, true)
            .HasFilter("destinatario_usuario_id IS NOT NULL")
            .HasDatabaseName("ix_cobrancas_destinatario");

        // Vencidas que a rotina registra (specs/030-cobrancas-recebidas, R8).
        builder.HasIndex(c => c.ValidaAte)
            .HasFilter("status = 'Pendente' AND valida_ate IS NOT NULL")
            .HasDatabaseName("ix_cobrancas_a_expirar");
    }
}
