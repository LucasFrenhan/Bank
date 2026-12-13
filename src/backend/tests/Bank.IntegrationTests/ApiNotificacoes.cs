using Bank.Modulos.Cartoes.Domain;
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

    /// <summary>
    /// Cartão do usuário com as faturas dadas (competência e sequência), gravados direto no banco de Cartões
    /// (specs/029-notificacoes-frontend, R2); devolve os ids das faturas, na ordem.
    /// </summary>
    internal static async Task<List<Guid>> GravarFaturasAsync(BankApiFactory factory, Guid usuarioId, params (DateOnly Competencia, short Sequencia)[] faturas)
    {
        await using var cartoes = factory.CriarContextoCartoes();
        var agora = DateTimeOffset.UtcNow;
        var cartao = Cartao.Emitir(CartaoId.Novo(agora), UsuarioId.De(usuarioId), Bandeira.Visa, "Lucas Silva",
            ValidadeCartao.DaEmissao(DateOnly.FromDateTime(agora.UtcDateTime)), 0, "7899", "imp-" + usuarioId.ToString("N"), 5000m, agora);
        var gravadas = faturas.Select(f => Fatura.Abrir(cartao.Id, CompetenciaFatura.DoMes(f.Competencia), f.Sequencia, agora)).ToList();

        // Só uma fatura não paga e não encerrada por competência: as anteriores da mesma competência saem encerradas.
        foreach (var anterior in gravadas.Where((f, i) => gravadas.Skip(i + 1).Any(g => g.Competencia == f.Competencia)))
        {
            anterior.Encerrar(anterior.Fechamento.AddDays(1), agora);
        }

        cartoes.Add(cartao);
        cartoes.AddRange(gravadas);
        await cartoes.SaveChangesAsync(TestContext.Current.CancellationToken);
        return [.. gravadas.Select(f => f.Id.Valor)];
    }

    /// <summary>Notificação "Fatura fechada" da fatura dada, gravada direto no banco, como as anteriores à spec 029.</summary>
    internal static async Task<Guid> GravarFaturaFechadaAsync(BankApiFactory factory, Guid usuarioId, Guid faturaId, DateTimeOffset instante)
    {
        await using var escopo = factory.CriarEscopo();
        var contexto = escopo.ServiceProvider.GetRequiredService<NotificacoesDbContext>();
        var notificacao = NotificacaoCliente.FaturaFechada(
            EventoId.De(Guid.CreateVersion7()), UsuarioId.De(usuarioId), faturaId, "7899", new DateOnly(2026, 12, 1), 299.90m, new DateOnly(2026, 12, 17), instante);
        contexto.NotificacoesCliente.Add(notificacao);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return notificacao.Id.Valor;
    }
}
