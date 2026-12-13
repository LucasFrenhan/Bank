using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Notificacoes.Infrastructure.Persistencia;

/// <summary>
/// Contexto de dados de Notificações (constituição, Princípio VIII: o módulo é dono dos próprios dados;
/// specs/023-modulo-notificacoes, research R9). Usa a conexão compartilhada do escopo e participa da unidade de
/// trabalho aberta pelo consumo. O schema evolui só pelas migrations deste módulo.
/// </summary>
internal sealed class NotificacoesDbContext(DbContextOptions<NotificacoesDbContext> options) : DbContext(options)
{
    /// <summary>Schema do módulo e do histórico de migrations.</summary>
    public const string Schema = "notificacoes";

    public DbSet<NotificacaoAuditoria> NotificacoesAuditoria => Set<NotificacaoAuditoria>();

    public DbSet<NotificacaoCliente> NotificacoesCliente => Set<NotificacaoCliente>();

    /// <summary>Identificadores tipados gravados como <c>uuid</c> (issue #43).</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<NotificacaoAuditoriaId>().HaveConversion<IdentificadorConverter<NotificacaoAuditoriaId>>();
        configurationBuilder.Properties<NotificacaoClienteId>().HaveConversion<IdentificadorConverter<NotificacaoClienteId>>();
        configurationBuilder.Properties<RecursoNotificacaoId>().HaveConversion<IdentificadorConverter<RecursoNotificacaoId>>();
        configurationBuilder.Properties<EventoId>().HaveConversion<IdentificadorConverter<EventoId>>();
        configurationBuilder.Properties<UsuarioId>().HaveConversion<IdentificadorConverter<UsuarioId>>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema); // dados do módulo no schema próprio (research R12)
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(NotificacoesDbContext).Assembly,
            tipo => tipo.Namespace == typeof(Configuracoes.NotificacaoAuditoriaConfiguracao).Namespace);
    }
}
