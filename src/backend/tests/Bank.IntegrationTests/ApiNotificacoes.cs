using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Notificacoes.Infrastructure.Persistencia;
using Bank.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.IntegrationTests;

/// <summary>Rotas e dados dos testes da caixa de notificações (specs/028-notificacoes-clientes).</summary>
public static class ApiNotificacoes
{
    public const string Notificacoes = "/api/v1/notificacoes";
    public const string Contagem = "/api/v1/notificacoes/nao-lidas/contagem";
    public const string MarcarTodas = "/api/v1/notificacoes/lidas";

    public static string MarcarLida(Guid notificacaoId) => $"{Notificacoes}/{notificacaoId}/lida";

    /// <summary>Grava notificações direto no banco, com os instantes dados (a mais nova por último), e devolve os ids.</summary>
    internal static async Task<List<Guid>> GravarAsync(BankApiFactory factory, Guid usuarioId, IEnumerable<DateTimeOffset> instantes, int lidas = 0)
    {
        await using var escopo = factory.CriarEscopo();
        var contexto = escopo.ServiceProvider.GetRequiredService<NotificacoesDbContext>();
        var notificacoes = instantes
            .Select(instante => NotificacaoCliente.TransferenciaRecebida(
                EventoId.De(Guid.CreateVersion7()), UsuarioId.De(usuarioId), Guid.CreateVersion7(), 10m, "Ana Souza", instante))
            .ToList();
        foreach (var n in notificacoes.Take(lidas))
        {
            n.MarcarLida(n.CriadoEm.AddMinutes(1));
        }

        contexto.NotificacoesCliente.AddRange(notificacoes);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return [.. notificacoes.Select(n => n.Id.Valor)];
    }

    /// <summary>Instantes de agora para trás, em segundos, com precisão de microssegundos.</summary>
    internal static IEnumerable<DateTimeOffset> Recentes(int quantidade)
    {
        var agora = DateTimeOffset.UtcNow;
        agora = agora.AddTicks(-(agora.Ticks % 10));
        return Enumerable.Range(0, quantidade).Select(i => agora.AddSeconds(-quantidade + i));
    }
}
