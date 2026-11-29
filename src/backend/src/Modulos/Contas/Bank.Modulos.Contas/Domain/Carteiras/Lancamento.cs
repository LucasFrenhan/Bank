using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Contas.Domain.Carteiras;

/// <summary>
/// Entrada imutável do razão de uma carteira (FR-008, FR-015): o saldo é a soma das entradas menos as saídas. Abertura
/// (saldo de demonstração) ou movimentação de outro contexto (um dos lados de uma transferência, pagamento de fatura ou
/// crédito de recebível), registrada com a origem da operação, sem chave estrangeira (specs/019-modulo-contas, FR-015;
/// research R3 e R4).
/// </summary>
internal sealed class Lancamento
{
    public const string DescricaoAbertura = "Saldo inicial de demonstração";

    private Lancamento()
    {
    }

    public LancamentoId Id { get; private set; }

    public CarteiraId CarteiraId { get; private set; }

    public TipoLancamento Tipo { get; private set; }

    public DirecaoLancamento Direcao { get; private set; }

    public decimal Valor { get; private set; }

    /// <summary>Tipo da operação de origem; nulo só na abertura (specs/019-modulo-contas, research R3).</summary>
    public TipoOrigem? TipoOrigem { get; private set; }

    /// <summary>Identificador da operação de origem, sem chave estrangeira (specs/019-modulo-contas, FR-015).</summary>
    public OrigemId? OrigemId { get; private set; }

    public string? Descricao { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    /// <summary>Entrada do saldo de demonstração atribuído no cadastro (spec 003, RN-05).</summary>
    public static Lancamento Abertura(CarteiraId carteiraId, decimal valor, DateTimeOffset agora)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);

        return new Lancamento
        {
            Id = LancamentoId.Novo(agora),
            CarteiraId = carteiraId,
            Tipo = TipoLancamento.Abertura,
            Direcao = DirecaoLancamento.Entrada,
            Valor = Dinheiro.NormalizarEscala(valor),
            Descricao = DescricaoAbertura,
            CriadoEm = agora,
        };
    }

    /// <summary>
    /// Lançamento de uma movimentação pedida pelo contrato (research R4): o tipo de origem é derivado do tipo do
    /// lançamento; a abertura não é movimentação.
    /// </summary>
    public static Lancamento DeMovimentacao(Movimentacao movimentacao, DirecaoLancamento direcao)
    {
        ArgumentNullException.ThrowIfNull(movimentacao);

        return new Lancamento
        {
            Id = LancamentoId.Novo(movimentacao.Em),
            CarteiraId = movimentacao.CarteiraId,
            Tipo = movimentacao.Tipo,
            Direcao = direcao,
            Valor = Dinheiro.NormalizarEscala(movimentacao.Valor),
            TipoOrigem = OrigemDo(movimentacao.Tipo),
            OrigemId = movimentacao.OrigemId,
            Descricao = movimentacao.Descricao,
            CriadoEm = movimentacao.Em,
        };
    }

    /// <summary>Tipo de origem de cada tipo de movimentação (data-model, "Preenchimento da origem").</summary>
    public static TipoOrigem OrigemDo(TipoLancamento tipo) => tipo switch
    {
        TipoLancamento.Transferencia => Contratos.TipoOrigem.Transferencia,
        TipoLancamento.PagamentoFatura => Contratos.TipoOrigem.Fatura,
        TipoLancamento.LiquidacaoRecebivel or TipoLancamento.AntecipacaoRecebivel => Contratos.TipoOrigem.Recebivel,
        _ => throw new ArgumentException("A abertura não é uma movimentação e não tem origem.", nameof(tipo)),
    };
}
