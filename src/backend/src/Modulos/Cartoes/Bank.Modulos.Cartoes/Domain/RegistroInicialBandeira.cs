using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Consumo que um cartão emitido antes da spec 025 tinha e que vai no primeiro registro na bandeira
/// (specs/025-bandeira-externa, FR-015; data-model §1). Enquanto o cartão está pendente, o pagamento de fatura abate daqui.
/// </summary>
internal sealed class RegistroInicialBandeira
{
    private RegistroInicialBandeira()
    {
    }

    public RegistroInicialBandeira(CartaoId cartaoId, decimal limiteUtilizado)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limiteUtilizado);
        CartaoId = cartaoId;
        LimiteUtilizado = limiteUtilizado;
    }

    public CartaoId CartaoId { get; private set; }

    public decimal LimiteUtilizado { get; private set; }

    /// <summary>Abate o total de uma fatura paga enquanto o cartão está pendente.</summary>
    public void Abater(decimal valor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);
        if (valor > LimiteUtilizado)
        {
            throw new InvalidOperationException("O abatimento deixaria o consumo do registro inicial negativo.");
        }

        LimiteUtilizado = Dinheiro.NormalizarEscala(LimiteUtilizado - valor);
    }
}
