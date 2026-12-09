namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Item imutável da fatura, com o estabelecimento e o valor (specs/014-cartao-credito-cobrancas, FR-026). Numa compra
/// parcelada, cada parcela é um lançamento na fatura da sua competência (specs/026-parcelamento-compras, research R2).
/// </summary>
internal sealed class LancamentoFatura
{
    private LancamentoFatura()
    {
    }

    public LancamentoFaturaId Id { get; private set; }

    public FaturaId FaturaId { get; private set; }

    public CompraCartaoId CompraId { get; private set; }

    public string Estabelecimento { get; private set; } = string.Empty;

    public string Descricao { get; private set; } = string.Empty;

    /// <summary>Valor desta parcela (na compra à vista, o valor da compra).</summary>
    public decimal Valor { get; private set; }

    /// <summary>1 a <see cref="QuantidadeParcelas"/>.</summary>
    public short NumeroParcela { get; private set; }

    /// <summary>1 na compra à vista.</summary>
    public short QuantidadeParcelas { get; private set; }

    public DateOnly DataCompra { get; private set; }

    public DateTimeOffset LancadoEm { get; private set; }

    internal static LancamentoFatura De(CompraCartao compra, Fatura fatura, int numeroParcela, decimal valor, DateTimeOffset agora) => new()
    {
        Id = LancamentoFaturaId.Novo(agora),
        FaturaId = fatura.Id,
        CompraId = compra.Id,
        Estabelecimento = compra.Estabelecimento,
        Descricao = compra.Descricao,
        Valor = valor,
        NumeroParcela = (short)numeroParcela,
        QuantidadeParcelas = (short)compra.Parcelas,
        DataCompra = compra.DataCompra,
        LancadoEm = agora,
    };
}
