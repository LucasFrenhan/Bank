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

    public Task<LiberacaoLimite?> ObterLiberacaoAsync(CartaoBandeiraId cartaoId, LiberacaoEmissorId liberacaoId, CancellationToken cancellationToken) =>
        contexto.LiberacoesLimite.AsNoTracking()
            .SingleOrDefaultAsync(l => l.CartaoId == cartaoId && l.LiberacaoId == liberacaoId, cancellationToken);

    public void Adicionar(LiberacaoLimite liberacao) => contexto.LiberacoesLimite.Add(liberacao);
}

/// <summary>Estornos e avisos (specs/027-pagamento-parcial-estorno); o bloqueio é o do cartão, feito antes por quem altera.</summary>
internal sealed class EstornoRepositorio(BandeiraDbContext contexto) : IEstornoRepositorio
{
    public Task<EstornoBandeira?> ObterAsync(EstornoBandeiraId id, CancellationToken cancellationToken) =>
        contexto.Estornos.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<EstornoBandeira?> ObterParaAlterarAsync(EstornoBandeiraId id, CancellationToken cancellationToken) =>
        contexto.Estornos.SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<EstornoBandeira?> ObterPorChaveAsync(string emissor, Guid chave, CancellationToken cancellationToken) =>
        contexto.Estornos.AsNoTracking()
            .SingleOrDefaultAsync(e => e.Emissor == emissor && e.ChaveIdempotencia == chave, cancellationToken);

    public Task<EstornoBandeira?> ObterAtivoAsync(AutorizacaoBandeiraId autorizacaoId, CancellationToken cancellationToken) =>
        contexto.Estornos.SingleOrDefaultAsync(
            e => e.AutorizacaoId == autorizacaoId && (e.Situacao == SituacaoEstornoBandeira.Pendente || e.Situacao == SituacaoEstornoBandeira.Aprovado),
            cancellationToken);

    public async Task<IReadOnlyList<EstornoBandeira>> ListarAsync(SituacaoEstornoBandeira? situacao, int limite, CancellationToken cancellationToken) =>
        await contexto.Estornos.AsNoTracking()
            .Where(e => situacao == null || e.Situacao == situacao)
            .OrderBy(e => e.CriadoEm).ThenBy(e => e.Id)
            .Take(limite)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EstornoBandeiraId>> ListarPendentesAsync(DateTimeOffset criadoAntesDe, int lote, CancellationToken cancellationToken) =>
        await contexto.Estornos
            .Where(e => e.Situacao == SituacaoEstornoBandeira.Pendente && e.CriadoEm < criadoAntesDe)
            .OrderBy(e => e.CriadoEm)
            .Select(e => e.Id)
            .Take(lote)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AvisoEstornoLido>> ListarAvisosAsync(string emissor, int limite, CancellationToken cancellationToken) =>
        (await contexto.AvisosEstorno.AsNoTracking()
            .Where(a => a.RecebidoEm == null)
            .Join(contexto.Estornos.AsNoTracking().Where(e => e.Emissor == emissor), a => a.EstornoId, e => e.Id, (a, e) => new { Aviso = a, Estorno = e })
            .OrderBy(x => x.Aviso.CriadoEm).ThenBy(x => x.Aviso.Id)
            .Take(limite)
            .ToListAsync(cancellationToken))
        .Select(x => new AvisoEstornoLido(x.Aviso, x.Estorno))
        .ToList();

    public Task<AvisoEstorno?> ObterAvisoAsync(AvisoEstornoId id, string emissor, CancellationToken cancellationToken) =>
        contexto.AvisosEstorno
            .Where(a => a.Id == id && contexto.Estornos.Any(e => e.Id == a.EstornoId && e.Emissor == emissor))
            .SingleOrDefaultAsync(cancellationToken);

    public void Adicionar(EstornoBandeira estorno) => contexto.Estornos.Add(estorno);

    public void Adicionar(AvisoEstorno aviso) => contexto.AvisosEstorno.Add(aviso);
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
