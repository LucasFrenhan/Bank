namespace Bandeira.Api.Domain;

/// <summary>Fatura em atraso informada pelo emissor: o cartão está inadimplente enquanto houver alguma (data-model §2).</summary>
internal sealed class FaturaEmAtraso
{
    private FaturaEmAtraso()
    {
    }

    public FaturaEmAtraso(CartaoBandeiraId cartaoId, FaturaEmissorId faturaId, DateTimeOffset avisadaEm)
    {
        CartaoId = cartaoId;
        FaturaId = faturaId;
        AvisadaEm = avisadaEm;
    }

    public CartaoBandeiraId CartaoId { get; private set; }

    public FaturaEmissorId FaturaId { get; private set; }

    public DateTimeOffset AvisadaEm { get; private set; }
}

/// <summary>Pagamento de fatura recebido; (<c>cartao_id</c>, <c>fatura_id</c>) é a idempotência (FR-008).</summary>
internal sealed class PagamentoFatura
{
    private PagamentoFatura()
    {
    }

    public PagamentoFatura(CartaoBandeiraId cartaoId, FaturaEmissorId faturaId, decimal valorLiberado, DateTimeOffset recebidoEm)
    {
        // Zero quando o pagamento só quitou juros: retira a inadimplência sem liberar limite (specs/027-pagamento-parcial-estorno, FR-007).
        if (valorLiberado < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(valorLiberado), "O valor liberado não pode ser negativo.");
        }

        CartaoId = cartaoId;
        FaturaId = faturaId;
        ValorLiberado = valorLiberado;
        RecebidoEm = recebidoEm;
    }

    public CartaoBandeiraId CartaoId { get; private set; }

    public FaturaEmissorId FaturaId { get; private set; }

    public decimal ValorLiberado { get; private set; }

    public DateTimeOffset RecebidoEm { get; private set; }
}
