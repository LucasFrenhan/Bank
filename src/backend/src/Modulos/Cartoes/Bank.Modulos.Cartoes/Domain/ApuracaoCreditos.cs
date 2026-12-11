using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// O que a apuração lançou: a sobra saída desta fatura (<c>CreditoTransferido</c>) e entrada na seguinte
/// (<c>CreditoEstorno</c>), e o limite que o crédito usado libera.
/// </summary>
internal sealed record ResultadoApuracao(IReadOnlyList<LancamentoFatura> Lancamentos, decimal CreditoUsado, decimal ValorLiberado)
{
    public static readonly ResultadoApuracao Vazia = new([], 0.00m, 0.00m);
}

/// <summary>
/// Apuração dos créditos de estorno quando a fatura fecha (liberação pela rotina diária ou adiantamento;
/// specs/027-pagamento-parcial-estorno, FR-016, FR-017, FR-018a; research R3, R4). Os créditos são usados do mais antigo
/// para o mais novo; a sobra sai dos mais novos e entra na fatura seguinte com a mesma compra de origem. O crédito quita
/// os juros antes do principal; só a parte que quitou principal libera limite.
/// </summary>
internal static class ApuracaoCreditos
{
    /// <summary>Créditos que passam dos débitos da fatura.</summary>
    public static decimal Sobra(Fatura fatura)
    {
        ArgumentNullException.ThrowIfNull(fatura);
        return Math.Max(0.00m, Dinheiro.NormalizarEscala(fatura.Creditos - fatura.Debitos));
    }

    /// <param name="creditos">Os lançamentos <c>CreditoEstorno</c> da fatura.</param>
    /// <param name="seguinte">Fatura não paga da competência seguinte; obrigatória se houver <see cref="Sobra"/>.</param>
    public static ResultadoApuracao Apurar(Fatura fatura, IReadOnlyList<LancamentoFatura> creditos, Fatura? seguinte, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(fatura);
        ArgumentNullException.ThrowIfNull(creditos);
        if (creditos.Any(c => c.Tipo != TipoLancamentoFatura.CreditoEstorno || c.FaturaId != fatura.Id))
        {
            throw new ArgumentException("Só os créditos de estorno da própria fatura.", nameof(creditos));
        }

        if (Dinheiro.NormalizarEscala(-creditos.Sum(c => c.Valor)) != fatura.Creditos)
        {
            throw new InvalidOperationException("Os créditos informados não são os da fatura.");
        }

        if (fatura.Creditos == 0)
        {
            return ResultadoApuracao.Vazia;
        }

        var usado = Math.Min(fatura.Creditos, fatura.Debitos);
        var liberado = Dinheiro.NormalizarEscala(usado - Math.Min(usado, fatura.JurosLancados));
        var sobra = Sobra(fatura);
        if (sobra == 0)
        {
            return new ResultadoApuracao([], usado, liberado);
        }

        var destino = seguinte ?? throw new ArgumentNullException(nameof(seguinte), "A sobra vai para a fatura seguinte.");
        if (destino.CartaoId != fatura.CartaoId || destino.Id == fatura.Id)
        {
            throw new ArgumentException("A sobra vai para outra fatura do mesmo cartão.", nameof(seguinte));
        }

        var lancamentos = new List<LancamentoFatura>();
        var falta = sobra;
        foreach (var credito in creditos.OrderByDescending(c => c.LancadoEm).ThenByDescending(c => c.Id.Valor))
        {
            var parte = Math.Min(falta, -credito.Valor);
            lancamentos.Add(fatura.Registrar(LancamentoFatura.CreditoTransferido(fatura, credito, parte, agora)));
            lancamentos.Add(destino.Registrar(LancamentoFatura.CreditoRecebido(destino, credito, parte, agora)));
            falta -= parte;
            if (falta == 0)
            {
                break;
            }
        }

        return new ResultadoApuracao(lancamentos, usado, liberado);
    }
}
