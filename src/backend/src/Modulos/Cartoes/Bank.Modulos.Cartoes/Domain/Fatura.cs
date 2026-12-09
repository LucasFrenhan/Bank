using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

internal enum SituacaoFatura
{
    Aberta = 1,
    Fechada = 2,
    Disponivel = 3,
    Vencida = 4,
    Paga = 5,
}

/// <summary>Quanto se paga por uma fatura em um dia.</summary>
internal sealed record PagamentoFatura(decimal Total, int DiasAtraso, decimal Juros)
{
    public decimal ValorAPagar => Total + Juros;
}

/// <summary>
/// Fatura mensal de um cartão (specs/014-cartao-credito-cobrancas, FR-024 a FR-028a; research R5). A
/// situação é derivada das datas. Protegida pelo bloqueio do cartão (R8).
/// </summary>
internal sealed class Fatura
{
    private Fatura()
    {
    }

    public FaturaId Id { get; private set; }

    public CartaoId CartaoId { get; private set; }

    /// <summary>Primeiro dia do mês da competência.</summary>
    public DateOnly Competencia { get; private set; }

    /// <summary>
    /// 1 normalmente; a seguinte quando a competência já tem fatura paga (adiantada), para que nenhuma compra caia em
    /// fatura paga (specs/026-parcelamento-compras, FR-018, FR-019; research R4).
    /// </summary>
    public short Sequencia { get; private set; }

    public DateOnly Inicio { get; private set; }

    public DateOnly Fechamento { get; private set; }

    /// <summary>Dia 10 ou próximo dia útil; avança para o dia da liberação se ela atrasar.</summary>
    public DateOnly Vencimento { get; private set; }

    public decimal Total { get; private set; }

    public DateTimeOffset? LiberadaEm { get; private set; }

    public DateTimeOffset? PagaEm { get; private set; }

    public decimal? TaxaJurosMensal { get; private set; }

    public int? DiasAtraso { get; private set; }

    public decimal? Juros { get; private set; }

    public decimal? ValorPago { get; private set; }

    public Guid? ChaveIdempotencia { get; private set; }

    /// <summary>Quando a rotina diária gravou o aviso <c>cartoes.fatura-vencida</c> (specs/025-bandeira-externa, R7).</summary>
    public DateTimeOffset? InadimplenciaAvisadaEm { get; private set; }

    /// <summary>Marca o aviso de inadimplência; idempotente (a primeira marca fica).</summary>
    public void MarcarInadimplenciaAvisada(DateTimeOffset agora) => InadimplenciaAvisadaEm ??= agora;

    public static Fatura Abrir(CartaoId cartaoId, CompetenciaFatura competencia, short sequencia, DateTimeOffset agora)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequencia, (short)1);
        return new()
        {
            Id = FaturaId.Novo(agora),
            CartaoId = cartaoId,
            Competencia = competencia.PrimeiroDiaDoMes,
            Sequencia = sequencia,
            Inicio = competencia.Inicio,
            Fechamento = competencia.Fechamento,
            Vencimento = competencia.Vencimento,
            Total = 0.00m,
        };
    }

    /// <summary>Situação no dia (Brasília).</summary>
    public SituacaoFatura Situacao(DateOnly hoje)
    {
        if (PagaEm is not null)
        {
            return SituacaoFatura.Paga;
        }

        if (LiberadaEm is not null)
        {
            return hoje > Vencimento ? SituacaoFatura.Vencida : SituacaoFatura.Disponivel;
        }

        return hoje > Fechamento ? SituacaoFatura.Fechada : SituacaoFatura.Aberta;
    }

    /// <summary>
    /// Lança a parcela <paramref name="numeroParcela"/> da compra (1 na compra à vista) e soma o valor dela no total; só
    /// antes da liberação e do pagamento (specs/026-parcelamento-compras, FR-009, FR-018; research R1, R2).
    /// </summary>
    public LancamentoFatura Lancar(CompraCartao compra, int numeroParcela, decimal valor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(compra);
        ArgumentOutOfRangeException.ThrowIfLessThan(numeroParcela, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(numeroParcela, compra.Parcelas);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);
        if (compra.CartaoId != CartaoId)
        {
            throw new InvalidOperationException("A compra é de outro cartão.");
        }

        if (LiberadaEm is not null)
        {
            throw new InvalidOperationException("Fatura já liberada não recebe lançamentos.");
        }

        if (PagaEm is not null)
        {
            throw new InvalidOperationException("Fatura paga não recebe lançamentos.");
        }

        Total = Dinheiro.NormalizarEscala(Total + valor);
        return LancamentoFatura.De(compra, this, numeroParcela, valor, agora);
    }

    /// <summary>
    /// Libera para pagamento depois do fechamento. Se o vencimento já passou, vence no dia da liberação,
    /// para não cobrar do cliente o atraso do sistema.
    /// </summary>
    public void Liberar(DateOnly hoje, DateTimeOffset agora)
    {
        if (hoje <= Fechamento)
        {
            throw new InvalidOperationException("A fatura só pode ser liberada depois do fechamento.");
        }

        if (LiberadaEm is not null)
        {
            throw new InvalidOperationException("A fatura já foi liberada.");
        }

        if (PagaEm is not null)
        {
            throw new InvalidOperationException("Fatura paga (adiantada) não é liberada.");
        }

        LiberadaEm = agora;
        if (hoje > Vencimento)
        {
            Vencimento = hoje;
        }
    }

    /// <summary>Valor a pagar no dia, com juros se vencida; só para fatura liberada e não paga.</summary>
    public PagamentoFatura CalcularPagamento(DateOnly hoje, decimal taxaJurosMensal)
    {
        var dias = Math.Max(0, hoje.DayNumber - Vencimento.DayNumber);
        return new PagamentoFatura(Total, dias, JurosAtraso.Calcular(Total, taxaJurosMensal, dias));
    }

    public Resultado<PagamentoFatura> Pagar(DateOnly hoje, decimal taxaJurosMensal, Guid chaveIdempotencia, DateTimeOffset agora)
    {
        if (Situacao(hoje) is not (SituacaoFatura.Disponivel or SituacaoFatura.Vencida))
        {
            return Resultado.Falha<PagamentoFatura>(ErrosFatura.NaoDisponivel);
        }

        var pagamento = CalcularPagamento(hoje, taxaJurosMensal);
        PagaEm = agora;
        TaxaJurosMensal = taxaJurosMensal;
        DiasAtraso = pagamento.DiasAtraso;
        Juros = pagamento.Juros;
        ValorPago = pagamento.ValorAPagar;
        ChaveIdempotencia = chaveIdempotencia;
        return Resultado.Ok(pagamento);
    }

    /// <summary>
    /// Débito na carteira pelo valor pago (com juros, se houver), pedido a Contas na transação do pagamento
    /// (specs/014-cartao-credito-cobrancas, FR-028; specs/019-modulo-contas, research R6).
    /// </summary>
    public Movimentacao DebitoDoPagamento(CarteiraId carteiraId, DateTimeOffset agora)
    {
        var valor = ValorPago ?? throw new InvalidOperationException("A fatura não foi paga.");
        var competencia = CompetenciaFatura.DoMes(Competencia);
        var descricao = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Pagamento da fatura {competencia.Mes:D2}/{competencia.Ano:D4}");
        return new Movimentacao(carteiraId, valor, TipoLancamento.PagamentoFatura, OrigemId.De(Id.Valor), descricao, agora);
    }
}
