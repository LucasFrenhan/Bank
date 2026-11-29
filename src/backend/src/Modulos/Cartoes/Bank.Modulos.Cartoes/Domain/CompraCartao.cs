using Bank.Modulos.Cartoes.Contratos;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Compra aprovada, imutável, já ligada à fatura do seu ciclo; vira lançamento da fatura no
/// processamento diário (specs/014-cartao-credito-cobrancas, FR-018, FR-024; research R5).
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

    public decimal Valor { get; private set; }

    /// <summary>Dia civil de Brasília que define o ciclo (pode diferir de <see cref="AutorizadaEm"/>: research R6).</summary>
    public DateOnly DataCompra { get; private set; }

    public DateTimeOffset AutorizadaEm { get; private set; }

    public static CompraCartao De(
        AutorizacaoCartao autorizacao,
        ReferenciaCobranca cobranca,
        string descricao,
        decimal valor,
        Fatura fatura,
        string estabelecimento,
        DateOnly dataCompra,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autorizacao);
        ArgumentException.ThrowIfNullOrWhiteSpace(descricao);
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
            Valor = valor,
            DataCompra = dataCompra,
            AutorizadaEm = agora,
        };
    }
}
