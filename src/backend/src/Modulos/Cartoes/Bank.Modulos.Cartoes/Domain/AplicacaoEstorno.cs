using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Uma parcela (lançamento <c>Compra</c>) da compra estornada, com a fatura em que está.</summary>
internal sealed record ParcelaEstornada(Fatura Fatura, LancamentoFatura Lancamento);

/// <summary>O que a aprovação do estorno lançou e quanto foi abatido (o que libera limite na hora; R4).</summary>
internal sealed record ResultadoAplicacaoEstorno(IReadOnlyList<LancamentoFatura> Lancamentos, decimal ValorAbatido);

/// <summary>
/// Aplicação do estorno aprovado nas faturas (specs/027-pagamento-parcial-estorno, FR-015, FR-016; research R3): cada
/// parcela em fatura aberta e não paga vira um <c>Estorno</c> negativo na mesma fatura (abatimento); as demais viram um
/// <c>CreditoEstorno</c> negativo na fatura não paga do ciclo de hoje. A soma dos lançamentos é −total da compra.
/// </summary>
internal static class AplicacaoEstorno
{
    /// <summary>Se alguma parcela vai virar crédito e, portanto, a fatura do ciclo de hoje é necessária.</summary>
    public static bool PrecisaDaFaturaDeHoje(IReadOnlyList<ParcelaEstornada> parcelas, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(parcelas);
        return parcelas.Any(p => !Abativel(p.Fatura, hoje));
    }

    /// <param name="faturaDeHoje">Fatura não paga do ciclo de hoje; obrigatória se <see cref="PrecisaDaFaturaDeHoje"/>.</param>
    public static ResultadoAplicacaoEstorno Aplicar(
        Estorno estorno, IReadOnlyList<ParcelaEstornada> parcelas, Fatura? faturaDeHoje, DateOnly hoje, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(estorno);
        ArgumentNullException.ThrowIfNull(parcelas);
        if (estorno.Estado != SituacaoEstorno.Aprovado)
        {
            throw new InvalidOperationException("Só o estorno aprovado é aplicado nas faturas.");
        }

        if (parcelas.Count == 0 || parcelas.Any(p => p.Lancamento.Tipo != TipoLancamentoFatura.Compra || p.Lancamento.CompraId != estorno.CompraId))
        {
            throw new ArgumentException("As parcelas são os lançamentos de compra da compra estornada.", nameof(parcelas));
        }

        if (Dinheiro.NormalizarEscala(parcelas.Sum(p => p.Lancamento.Valor)) != estorno.Valor)
        {
            throw new InvalidOperationException("As parcelas lançadas não somam o total da compra.");
        }

        var lancamentos = new List<LancamentoFatura>();
        var abatido = 0.00m;
        foreach (var (fatura, parcela) in parcelas.OrderBy(p => p.Lancamento.NumeroParcela))
        {
            if (Abativel(fatura, hoje))
            {
                lancamentos.Add(fatura.Registrar(LancamentoFatura.Estorno(fatura, parcela, estorno.Id, agora)));
                abatido += parcela.Valor;
                continue;
            }

            var destino = faturaDeHoje ?? throw new ArgumentNullException(nameof(faturaDeHoje), "A parcela vira crédito na fatura do ciclo de hoje.");
            if (destino.CartaoId != estorno.CartaoId || destino.Situacao(hoje) != SituacaoFatura.Aberta)
            {
                throw new ArgumentException("O crédito vai para a fatura aberta e não paga do ciclo de hoje, do mesmo cartão.", nameof(faturaDeHoje));
            }

            lancamentos.Add(destino.Registrar(LancamentoFatura.CreditoEstorno(destino, parcela, estorno.Id, agora)));
        }

        return new ResultadoAplicacaoEstorno(lancamentos, Dinheiro.NormalizarEscala(abatido));
    }

    /// <summary>Aberta (antes do fechamento) e não paga: aceita o abatimento.</summary>
    private static bool Abativel(Fatura fatura, DateOnly hoje) => fatura.Situacao(hoje) == SituacaoFatura.Aberta;
}
