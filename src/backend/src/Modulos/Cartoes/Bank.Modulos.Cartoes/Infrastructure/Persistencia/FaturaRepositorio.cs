using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia;

/// <summary>Faturas, com o cartão bloqueado por quem chama (specs/014-cartao-credito-cobrancas, research R5, R7, R8).</summary>
internal sealed class FaturaRepositorio(CartoesDbContext contexto) : IFaturaRepositorio
{
    public async Task<Fatura> ObterOuAbrirNaoPagaAsync(CartaoId cartaoId, CompetenciaFatura competencia, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var mes = competencia.PrimeiroDiaDoMes;

        // A aberta nesta unidade de trabalho ainda não está no banco.
        var fatura = contexto.Faturas.Local.FirstOrDefault(f => f.CartaoId == cartaoId && f.Competencia == mes && f.PagaEm == null && f.EncerradaEm == null)
            ?? await contexto.Faturas.SingleOrDefaultAsync(f => f.CartaoId == cartaoId && f.Competencia == mes && f.PagaEm == null && f.EncerradaEm == null, cancellationToken);
        if (fatura is null)
        {
            var ultima = await contexto.Faturas
                .Where(f => f.CartaoId == cartaoId && f.Competencia == mes)
                .MaxAsync(f => (short?)f.Sequencia, cancellationToken) ?? 0;
            fatura = Fatura.Abrir(cartaoId, competencia, (short)(ultima + 1), agora);
            contexto.Faturas.Add(fatura);
        }

        return fatura;
    }

    public Task<Fatura?> ObterAsync(CartaoId cartaoId, CompetenciaFatura competencia, short sequencia, CancellationToken cancellationToken)
    {
        var mes = competencia.PrimeiroDiaDoMes;
        return contexto.Faturas.SingleOrDefaultAsync(f => f.CartaoId == cartaoId && f.Competencia == mes && f.Sequencia == sequencia, cancellationToken);
    }

    public async Task<FaturaPagaPorChave?> ObterPagaPorChaveAsync(CartaoId cartaoId, Guid chaveIdempotencia, CancellationToken cancellationToken)
    {
        var paga = await contexto.Faturas.AsNoTracking()
            .Where(f => f.CartaoId == cartaoId && f.ChaveIdempotencia == chaveIdempotencia)
            .Select(f => new { f.Competencia, f.Sequencia, f.ValorPago, f.Total, f.Juros })
            .SingleOrDefaultAsync(cancellationToken);
        return paga is null
            ? null
            : new FaturaPagaPorChave(CompetenciaFatura.DoMes(paga.Competencia), paga.Sequencia, paga.ValorPago ?? 0m, paga.ValorPago < paga.Total + (paga.Juros ?? 0m));
    }

    public Task<bool> ExisteVencidaAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken) =>
        contexto.Faturas.AnyAsync(f => f.CartaoId == cartaoId && f.LiberadaEm != null && f.PagaEm == null && f.Vencimento < hoje, cancellationToken);

    public async Task<IReadOnlyList<Fatura>> ListarVencidasNaoPagasAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken) =>
        await contexto.Faturas
            .Where(f => f.CartaoId == cartaoId && f.LiberadaEm != null && f.PagaEm == null && f.Vencimento < hoje)
            .OrderBy(f => f.Vencimento)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CartaoId>> ListarCartoesComInadimplenciaAAvisarAsync(DateOnly hoje, CancellationToken cancellationToken) =>
        await contexto.Faturas.AsNoTracking()
            .Where(f => f.PagaEm == null && f.InadimplenciaAvisadaEm == null && f.LiberadaEm != null && f.Vencimento < hoje
                && contexto.Cartoes.Any(c => c.Id == f.CartaoId && c.Estado == EstadoCartao.Ativo))
            .Select(f => f.CartaoId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Fatura>> ListarInadimplenciasAAvisarAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken) =>
        await contexto.Faturas
            .Where(f => f.CartaoId == cartaoId && f.PagaEm == null && f.InadimplenciaAvisadaEm == null && f.LiberadaEm != null && f.Vencimento < hoje)
            .OrderBy(f => f.Vencimento)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CartaoId>> ListarCartoesComLembreteAEnviarAsync(DateOnly hoje, int antecedenciaDias, CancellationToken cancellationToken)
    {
        var limite = hoje.AddDays(antecedenciaDias);
        return await contexto.Faturas.AsNoTracking()
            .Where(f => f.LiberadaEm != null && f.PagaEm == null && f.LembreteVencimentoEm == null && f.Vencimento >= hoje && f.Vencimento <= limite)
            .Select(f => f.CartaoId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Fatura>> ListarLembretesAEnviarAsync(CartaoId cartaoId, DateOnly hoje, int antecedenciaDias, CancellationToken cancellationToken)
    {
        var limite = hoje.AddDays(antecedenciaDias);
        return await contexto.Faturas
            .Where(f => f.CartaoId == cartaoId && f.LiberadaEm != null && f.PagaEm == null && f.LembreteVencimentoEm == null
                && f.Vencimento >= hoje && f.Vencimento <= limite)
            .OrderBy(f => f.Vencimento)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CartaoId>> ListarCartoesAProcessarAsync(DateOnly hoje, CancellationToken cancellationToken) =>
        await contexto.Faturas.AsNoTracking()
            .Where(f => f.LiberadaEm == null && f.PagaEm == null && f.EncerradaEm == null
                && (f.Fechamento < hoje
                    || contexto.ComprasCartao.Any(c => c.FaturaId == f.Id && c.DataCompra < hoje
                        && !contexto.LancamentosFatura.Any(l => l.CompraId == c.Id && l.Tipo == TipoLancamentoFatura.Compra))))
            .Select(f => f.CartaoId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FaturaAProcessar>> ListarNaoLiberadasAsync(CartaoId cartaoId, CancellationToken cancellationToken)
    {
        var faturas = await contexto.Faturas
            .Where(f => f.CartaoId == cartaoId && f.LiberadaEm == null && f.PagaEm == null && f.EncerradaEm == null)
            .OrderBy(f => f.Competencia)
            .ToListAsync(cancellationToken);
        var ids = faturas.ConvertAll(f => f.Id);
        var compras = await contexto.ComprasCartao.AsNoTracking()
            .Where(c => ids.Contains(c.FaturaId) && !contexto.LancamentosFatura.Any(l => l.CompraId == c.Id && l.Tipo == TipoLancamentoFatura.Compra))
            .OrderBy(c => c.AutorizadaEm)
            .ToListAsync(cancellationToken);

        return [.. faturas.Select(f => new FaturaAProcessar(f, compras.FindAll(c => c.FaturaId == f.Id)))];
    }

    public async Task<IReadOnlyList<ParcelaEstornada>> ListarParcelasAsync(CompraCartaoId compraId, CancellationToken cancellationToken)
    {
        var parcelas = await contexto.LancamentosFatura
            .Where(l => l.CompraId == compraId && l.Tipo == TipoLancamentoFatura.Compra)
            .OrderBy(l => l.NumeroParcela)
            .ToListAsync(cancellationToken);
        var ids = parcelas.ConvertAll(l => l.FaturaId);
        var faturas = await contexto.Faturas.Where(f => ids.Contains(f.Id)).ToListAsync(cancellationToken);
        return [.. parcelas.Select(l => new ParcelaEstornada(faturas.Single(f => f.Id == l.FaturaId), l))];
    }

    public async Task<IReadOnlyList<LancamentoFatura>> ListarCreditosAsync(FaturaId faturaId, CancellationToken cancellationToken)
    {
        var gravados = await contexto.LancamentosFatura
            .Where(l => l.FaturaId == faturaId && l.Tipo == TipoLancamentoFatura.CreditoEstorno)
            .ToListAsync(cancellationToken);
        var locais = contexto.LancamentosFatura.Local.Where(l => l.FaturaId == faturaId && l.Tipo == TipoLancamentoFatura.CreditoEstorno);
        return [.. gravados.Union(locais).OrderBy(l => l.LancadoEm).ThenBy(l => l.Id.Valor)];
    }

    public void Adicionar(LancamentoFatura lancamento) => contexto.LancamentosFatura.Add(lancamento);
}
