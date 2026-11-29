using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Bank.Modulos.Contas.Infrastructure.Persistencia;

/// <summary>
/// Cria, ao iniciar, o lançamento de abertura das carteiras cujo saldo não está coberto por
/// lançamentos (carteiras anteriores ao razão) — specs/006-transferencias, FR-016; research R5.
/// Só roda com <see cref="PersistenciaContasOptions.CriarLancamentosDeAberturaNaInicializacao"/>
/// ligado (Development e Testing; nunca em Production). Registrado depois das migrations de Contas
/// (specs/019-modulo-contas, research R12). A data de cadastro do titular vem do contrato de Identidade, sem join entre
/// schemas (specs/018-modulo-identidade, research R12).
/// </summary>
internal sealed partial class LancamentosDeAberturaNaInicializacao(
    IServiceScopeFactory scopeFactory,
    IOptions<PersistenciaContasOptions> opcoes,
    ILogger<LancamentosDeAberturaNaInicializacao> logger) : IHostedService
{
    public const string ArquivoConsulta = "Consultas/CarteirasSemAbertura.sql";
    public const string ArquivoInsercao = "Consultas/InserirLancamentoDeAbertura.sql";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!opcoes.Value.CriarLancamentosDeAberturaNaInicializacao)
        {
            return;
        }

        await using var escopo = scopeFactory.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<ContasDbContext>();
        var identidade = escopo.ServiceProvider.GetRequiredService<IConsultasIdentidade>();

        var carteiras = await contexto.Database.SqlQueryRaw<CarteiraSemAbertura>(SqlContas.Ler(ArquivoConsulta)).ToListAsync(cancellationToken);
        if (carteiras.Count == 0)
        {
            return;
        }

        var titulares = await identidade.ObterTitularesAsync([.. carteiras.Select(c => UsuarioId.De(c.UsuarioId))], cancellationToken);
        foreach (var carteira in carteiras)
        {
            if (!titulares.TryGetValue(UsuarioId.De(carteira.UsuarioId), out var titular))
            {
                LogSemTitular(logger, carteira.CarteiraId);
                continue;
            }

            await contexto.Database.ExecuteSqlRawAsync(
                SqlContas.Ler(ArquivoInsercao),
                [new NpgsqlParameter("carteira_id", carteira.CarteiraId), new NpgsqlParameter("valor", carteira.Valor), new NpgsqlParameter("criado_em", titular.CriadoEm)],
                cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Carteira {CarteiraId} sem titular em Identidade; lançamento de abertura não criado")]
    private static partial void LogSemTitular(ILogger logger, Guid carteiraId);

    /// <summary>Linha de <c>CarteirasSemAbertura.sql</c>.</summary>
    internal sealed record CarteiraSemAbertura(Guid CarteiraId, Guid UsuarioId, decimal Valor);
}
