using System.Reflection;
using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bandeira.Api.Infrastructure.Persistencia;

/// <summary>Lê os <c>.sql</c> embutidos de <c>Infrastructure/Persistencia/Sql</c>.</summary>
internal static class SqlBandeira
{
    private const string Prefixo = "Bandeira.Api.Infrastructure.Persistencia.Sql.";

    public static string Ler(string caminho)
    {
        var nome = Prefixo + caminho.Replace('/', '.');
        using var fluxo = Assembly.GetExecutingAssembly().GetManifestResourceStream(nome)
            ?? throw new InvalidOperationException($"Recurso SQL {nome} não encontrado.");
        using var leitor = new StreamReader(fluxo);
        return leitor.ReadToEnd();
    }
}

internal sealed class CartaoBandeiraRepositorio(BandeiraDbContext contexto) : ICartaoBandeiraRepositorio
{
    private static readonly Lazy<string> SqlBloqueio = new(() => SqlBandeira.Ler("Consultas/BloquearCartaoBandeira.sql"));

    public Task<CartaoBandeira?> ObterAsync(CartaoBandeiraId id, string emissor, CancellationToken cancellationToken) =>
        contexto.Cartoes.AsNoTracking().Include(c => c.FaturasEmAtraso)
            .SingleOrDefaultAsync(c => c.Id == id && c.Emissor == emissor, cancellationToken);

    public Task<CartaoBandeira?> ObterPorChaveRegistroAsync(string emissor, Guid chave, CancellationToken cancellationToken) =>
        contexto.Cartoes.AsNoTracking().Include(c => c.FaturasEmAtraso)
            .SingleOrDefaultAsync(c => c.Emissor == emissor && c.ChaveRegistro == chave, cancellationToken);

    public Task<bool> ExisteImpressaoAsync(string impressaoNumero, CancellationToken cancellationToken) =>
        contexto.Cartoes.AnyAsync(c => c.ImpressaoNumero == impressaoNumero, cancellationToken);

    public async Task<CartaoBandeiraId?> ObterIdPorImpressaoAsync(string impressaoNumero, string emissor, CancellationToken cancellationToken) =>
        await contexto.Cartoes.Where(c => c.ImpressaoNumero == impressaoNumero && c.Emissor == emissor)
            .Select(c => (CartaoBandeiraId?)c.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<CartaoBandeira?> BloquearAsync(CartaoBandeiraId id, CancellationToken cancellationToken)
    {
        if (contexto.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("O bloqueio do cartão exige uma transação.");
        }

        var cartao = (await contexto.Cartoes
            .FromSqlRaw(SqlBloqueio.Value, new NpgsqlParameter("id", id.Valor))
            .ToListAsync(cancellationToken)).SingleOrDefault();
        if (cartao is not null)
        {
            await contexto.Entry(cartao).Collection(c => c.FaturasEmAtraso).LoadAsync(cancellationToken);
        }

        return cartao;
    }

    public void Adicionar(CartaoBandeira cartao) => contexto.Cartoes.Add(cartao);
}

internal sealed class AutorizacaoBandeiraRepositorio(BandeiraDbContext contexto) : IAutorizacaoBandeiraRepositorio
{
    public Task<AutorizacaoBandeira?> ObterPorChaveAsync(string emissor, Guid chave, CancellationToken cancellationToken) =>
        contexto.Autorizacoes.AsNoTracking()
            .SingleOrDefaultAsync(a => a.Emissor == emissor && a.ChaveIdempotencia == chave, cancellationToken);

    public Task<AutorizacaoBandeira?> ObterAsync(AutorizacaoBandeiraId id, string? emissor, CancellationToken cancellationToken) =>
        contexto.Autorizacoes.AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == id && (emissor == null || a.Emissor == emissor), cancellationToken);

    public Task<AutorizacaoBandeira?> ObterParaAlterarAsync(AutorizacaoBandeiraId id, CancellationToken cancellationToken) =>
        contexto.Autorizacoes.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AutorizacaoBandeiraId>> ListarReservasVencidasAsync(DateTimeOffset agora, int lote, CancellationToken cancellationToken) =>
        await contexto.Autorizacoes
            .Where(a => a.Estado == EstadoReserva.Reservada && a.ReservadaAte < agora)
            .OrderBy(a => a.ReservadaAte)
            .Select(a => a.Id)
            .Take(lote)
            .ToListAsync(cancellationToken);

    public void Adicionar(AutorizacaoBandeira autorizacao) => contexto.Autorizacoes.Add(autorizacao);
}

internal sealed class AvisosRepositorio(BandeiraDbContext contexto) : IAvisosRepositorio
{
    public Task<PagamentoFatura?> ObterPagamentoAsync(CartaoBandeiraId cartaoId, FaturaEmissorId faturaId, CancellationToken cancellationToken) =>
        contexto.PagamentosFatura.AsNoTracking()
            .SingleOrDefaultAsync(p => p.CartaoId == cartaoId && p.FaturaId == faturaId, cancellationToken);

    public void Adicionar(PagamentoFatura pagamento) => contexto.PagamentosFatura.Add(pagamento);
}

/// <summary>Transação explícita por operação; o estado rastreado não sobrevive entre operações.</summary>
internal sealed class UnidadeDeTrabalho(BandeiraDbContext contexto) : IUnidadeDeTrabalho
{
    private const string ViolacaoUnicidade = "23505";

    public async Task<T> EmTransacaoAsync<T>(Func<CancellationToken, Task<T>> operacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operacao);
        contexto.ChangeTracker.Clear();
        await using var transacao = await contexto.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var resultado = await operacao(cancellationToken);
            await contexto.SaveChangesAsync(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
            return resultado;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: ViolacaoUnicidade })
        {
            contexto.ChangeTracker.Clear();
            throw new ViolacaoUnicidadeException("Chave única já gravada por outra requisição.", ex);
        }
        catch
        {
            contexto.ChangeTracker.Clear();
            throw;
        }
    }
}
