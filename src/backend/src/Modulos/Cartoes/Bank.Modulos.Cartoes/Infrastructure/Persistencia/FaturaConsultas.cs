using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia;

/// <summary>Leitura de faturas (specs/014-cartao-credito-cobrancas, FR-027).</summary>
internal sealed class FaturaConsultas(CartoesDbContext contexto) : IFaturaConsultas
{
    public async Task<IReadOnlyList<Fatura>> ListarAsync(CartaoId cartaoId, CancellationToken cancellationToken) =>
        await contexto.Faturas.AsNoTracking()
            .Where(f => f.CartaoId == cartaoId)
            .OrderByDescending(f => f.Competencia)
            .ThenByDescending(f => f.Sequencia)
            .ToListAsync(cancellationToken);

    public Task<Fatura?> ObterAsync(CartaoId cartaoId, CompetenciaFatura competencia, short sequencia, CancellationToken cancellationToken)
    {
        var mes = competencia.PrimeiroDiaDoMes;
        return contexto.Faturas.AsNoTracking().SingleOrDefaultAsync(f => f.CartaoId == cartaoId && f.Competencia == mes && f.Sequencia == sequencia, cancellationToken);
    }

    public Task<bool> ExisteVencidaAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken) =>
        contexto.Faturas.AsNoTracking().AnyAsync(f => f.CartaoId == cartaoId && f.LiberadaEm != null && f.PagaEm == null && f.Vencimento < hoje, cancellationToken);

    public async Task<IReadOnlyList<ItemFatura>> ListarLancamentosAsync(FaturaId faturaId, CancellationToken cancellationToken)
    {
        var lancamentos = await contexto.LancamentosFatura.AsNoTracking()
            .Where(l => l.FaturaId == faturaId)
            .OrderByDescending(l => l.DataCompra)
            .ThenByDescending(l => l.Id)
            .ToListAsync(cancellationToken);

        // Uma só consulta para as parcelas das compras parceladas desta fatura, com a situação da fatura de cada uma (R9).
        // Só as parcelas de compra contam no "quanto falta" (specs/027-pagamento-parcial-estorno, data-model §1).
        var compras = lancamentos.Where(l => l.Tipo == TipoLancamentoFatura.Compra && l.QuantidadeParcelas > 1).Select(l => l.CompraId!.Value).Distinct().ToList();
        var parcelas = compras.Count == 0
            ? []
            : await (from l in contexto.LancamentosFatura.AsNoTracking()
                     join f in contexto.Faturas.AsNoTracking() on l.FaturaId equals f.Id
                     where l.Tipo == TipoLancamentoFatura.Compra && compras.Contains(l.CompraId!.Value)
                     select new ParcelaDaCompra(l.CompraId!.Value, l.NumeroParcela, l.Valor, f.PagaEm != null))
                .ToListAsync(cancellationToken);

        return [.. lancamentos.Select(l => ItemDe(l, parcelas))];
    }

    private static ItemFatura ItemDe(LancamentoFatura lancamento, IReadOnlyList<ParcelaDaCompra> parcelas)
    {
        if (lancamento.Tipo != TipoLancamentoFatura.Compra || lancamento.QuantidadeParcelas <= 1)
        {
            return new ItemFatura(
                lancamento.Estabelecimento, lancamento.Descricao, lancamento.Valor, lancamento.DataCompra, Tipo: lancamento.Tipo, TaxaPercentual: lancamento.TaxaPercentual);
        }

        var seguintes = parcelas.Where(p => p.CompraId == lancamento.CompraId && p.Numero > lancamento.NumeroParcela).ToList();
        var naoPagas = seguintes.Where(p => !p.Paga).ToList();
        return new ItemFatura(
            lancamento.Estabelecimento,
            lancamento.Descricao,
            lancamento.Valor,
            lancamento.DataCompra,
            new ParcelaDoItem(lancamento.NumeroParcela, lancamento.QuantidadeParcelas),
            new RestanteDoItem(naoPagas.Sum(p => p.Valor), naoPagas.Count, seguintes.Count - naoPagas.Count));
    }

    private sealed record ParcelaDaCompra(CompraCartaoId CompraId, short Numero, decimal Valor, bool Paga);
}
