using Bank.Modulos.Cartoes.Contratos;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Compra aprovada, imutável, ligada à fatura da parcela 1; vira lançamento(s) na aprovação, uma parcela por fatura
/// de competência (specs/014-cartao-credito-cobrancas, FR-018, FR-024; specs/026-parcelamento-compras, research R1).
/// </summary>
internal sealed class CompraCartao
{
    /// <summary>Mesmo tamanho da descrição da cobrança (coluna inalterada; specs/021-modulo-cartoes, research R12).</summary>
    public const int TamanhoMaximoDescricao = 200;

    private CompraCartao()
    {
    }

    public CompraCartaoId Id { get; private set; }

    public CartaoId CartaoId { get; private set; }

    /// <summary>Cobrança paga ou tentada, sem chave estrangeira (specs/021-modulo-cartoes, FR-008; research R3).</summary>
    public ReferenciaCobranca CobrancaId { get; private set; }

    public AutorizacaoCartaoId AutorizacaoId { get; private set; }

    public FaturaId FaturaId { get; private set; }

    /// <summary>Razão social do lojista no momento da compra (FR-026).</summary>
    public string Estabelecimento { get; private set; } = string.Empty;

    public string Descricao { get; private set; } = string.Empty;

    /// <summary>Valor da cobrança, sem juros (o que o cobrador recebe).</summary>
    public decimal Valor { get; private set; }

    /// <summary>1 a 24 (specs/026-parcelamento-compras).</summary>
    public int Parcelas { get; private set; }

    public decimal JurosPercentual { get; private set; }

    /// <summary>Total no cartão, com juros: o valor reservado na bandeira.</summary>
    public decimal Total { get; private set; }

    /// <summary>Dia civil de Brasília que define o ciclo (pode diferir de <see cref="AutorizadaEm"/>: research R6).</summary>
    public DateOnly DataCompra { get; private set; }

    public DateTimeOffset AutorizadaEm { get; private set; }

    public static CompraCartao De(
        AutorizacaoCartao autorizacao,
        ReferenciaCobranca cobranca,
        string descricao,
        PlanoParcelamento plano,
        Fatura fatura,
        string estabelecimento,
        DateOnly dataCompra,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autorizacao);
        ArgumentException.ThrowIfNullOrWhiteSpace(descricao);
        ArgumentNullException.ThrowIfNull(plano);
        ArgumentNullException.ThrowIfNull(fatura);
        ArgumentException.ThrowIfNullOrWhiteSpace(estabelecimento);
        if (autorizacao.CartaoId != fatura.CartaoId)
        {
            throw new InvalidOperationException("A autorização não é do cartão da fatura.");
        }

        return new CompraCartao
        {
            Id = CompraCartaoId.Novo(agora),
            CartaoId = fatura.CartaoId,
            CobrancaId = cobranca,
            AutorizacaoId = autorizacao.Id,
            FaturaId = fatura.Id,
            Estabelecimento = estabelecimento,
            Descricao = descricao,
            Valor = plano.Valor,
            Parcelas = plano.Parcelas,
            JurosPercentual = plano.JurosPercentual,
            Total = plano.Total,
            DataCompra = dataCompra,
            AutorizadaEm = agora,
        };
    }
}
