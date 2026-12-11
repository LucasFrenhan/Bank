using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia;

/// <summary>
/// Estornos e avisos (specs/027-pagamento-parcial-estorno, data-model §1). Não há bloqueio próprio: quem escreve bloqueia
/// antes o cartão da compra (research R5).
/// </summary>
internal sealed class EstornoRepositorio(CartoesDbContext contexto) : IEstornoRepositorio
{
    public Task<CompraEstornavel?> ObterCompraDaCobrancaAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken) =>
        (from compra in contexto.ComprasCartao.AsNoTracking()
         join autorizacao in contexto.AutorizacoesCartao.AsNoTracking() on compra.AutorizacaoId equals autorizacao.Id
         where compra.CobrancaId == cobranca
         select new CompraEstornavel(compra, autorizacao.AutorizacaoBandeiraId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<CompraEstornavel?> ObterCompraDaAutorizacaoAsync(AutorizacaoBandeiraId autorizacao, CancellationToken cancellationToken) =>
        (from compra in contexto.ComprasCartao.AsNoTracking()
         join a in contexto.AutorizacoesCartao.AsNoTracking() on compra.AutorizacaoId equals a.Id
         where a.AutorizacaoBandeiraId == autorizacao
         select new CompraEstornavel(compra, a.AutorizacaoBandeiraId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<ReferenciaEstorno?> ObterReferenciaAsync(EstornoId estornoId, CancellationToken cancellationToken) =>
        contexto.Estornos.AsNoTracking().Where(e => e.Id == estornoId).Select(e => new ReferenciaEstorno(e.CobrancaId, e.CartaoId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<Estorno?> ObterAsync(EstornoId estornoId, CancellationToken cancellationToken) =>
        contexto.Estornos.SingleOrDefaultAsync(e => e.Id == estornoId, cancellationToken);

    public Task<Estorno?> ObterAtivoAsync(CompraCartaoId compraId, CancellationToken cancellationToken) =>
        contexto.Estornos.SingleOrDefaultAsync(
            e => e.CompraId == compraId && (e.Estado == SituacaoEstorno.AguardandoBandeira || e.Estado == SituacaoEstorno.Aprovado), cancellationToken);

    public Task<Estorno?> ObterUltimoExpiradoAsync(CompraCartaoId compraId, CancellationToken cancellationToken) =>
        contexto.Estornos.Where(e => e.CompraId == compraId && e.Estado == SituacaoEstorno.Expirado)
            .OrderByDescending(e => e.SolicitadoEm).ThenByDescending(e => e.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> IdDaBandeiraEmUsoAsync(EstornoBandeiraId estornoBandeiraId, CancellationToken cancellationToken) =>
        contexto.Estornos.AnyAsync(e => e.EstornoBandeiraId == estornoBandeiraId, cancellationToken);

    public Task<Estorno?> ObterPorChaveAsync(CompraCartaoId compraId, Guid chaveIdempotencia, CancellationToken cancellationToken) =>
        contexto.Estornos.SingleOrDefaultAsync(e => e.CompraId == compraId && e.ChaveIdempotencia == chaveIdempotencia, cancellationToken);

    public async Task<IReadOnlyList<Estorno>> ListarMaisRecentesAsync(IReadOnlyCollection<ReferenciaCobranca> cobrancas, CancellationToken cancellationToken)
    {
        var lista = cobrancas.ToList();
        var estornos = await contexto.Estornos.AsNoTracking().Where(e => lista.Contains(e.CobrancaId)).ToListAsync(cancellationToken);
        return [.. estornos.GroupBy(e => e.CobrancaId).Select(g => g.OrderByDescending(e => e.SolicitadoEm).ThenByDescending(e => e.Id.Valor).First())];
    }

    public async Task<IReadOnlyList<Estorno>> ListarMaisRecentesDasComprasAsync(IReadOnlyCollection<CompraCartaoId> compras, CancellationToken cancellationToken)
    {
        var lista = compras.ToList();
        var estornos = await contexto.Estornos.AsNoTracking().Where(e => lista.Contains(e.CompraId)).ToListAsync(cancellationToken);
        return [.. estornos.GroupBy(e => e.CompraId).Select(g => g.OrderByDescending(e => e.SolicitadoEm).ThenByDescending(e => e.Id.Valor).First())];
    }

    public async Task<IReadOnlyList<EstornoId>> ListarAExpirarAsync(DateTimeOffset enviadosAntesDe, int lote, CancellationToken cancellationToken) =>
        await contexto.Estornos.AsNoTracking()
            .Where(e => e.Estado == SituacaoEstorno.AguardandoBandeira && e.EnviadoEm != null && e.EnviadoEm < enviadosAntesDe)
            .OrderBy(e => e.EnviadoEm)
            .Select(e => e.Id)
            .Take(lote)
            .ToListAsync(cancellationToken);

    public Task<bool> AvisoProcessadoAsync(AvisoEstornoBandeiraId avisoId, CancellationToken cancellationToken) =>
        contexto.AvisosEstorno.AnyAsync(a => a.AvisoId == avisoId, cancellationToken);

    public void Adicionar(Estorno estorno) => contexto.Estornos.Add(estorno);

    public void Adicionar(AvisoEstorno aviso) => contexto.AvisosEstorno.Add(aviso);
}
