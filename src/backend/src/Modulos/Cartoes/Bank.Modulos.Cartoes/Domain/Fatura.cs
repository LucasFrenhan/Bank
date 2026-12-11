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

    /// <summary>Fechou sem valor a pagar (specs/027-pagamento-parcial-estorno, research R3): não é liberada nem vence.</summary>
    Encerrada = 6,
}

/// <summary>
/// Se a fatura pode ser adiantada e, se não, o motivo (specs/026-parcelamento-compras, FR-016a):
/// <c>nao-aberta</c>, <c>sem-valor</c> ou <c>fatura-vencida-pendente</c>.
/// </summary>
internal sealed record AdiantamentoFatura(bool Disponivel, string? Motivo)
{
    public const string NaoAberta = "nao-aberta";
    public const string SemValor = "sem-valor";
    public const string VencidaPendente = "fatura-vencida-pendente";

    public static readonly AdiantamentoFatura Permitido = new(true, null);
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

    /// <summary>
    /// Compras, saldo anterior, juros e créditos transferidos, menos os abatimentos (specs/027-pagamento-parcial-estorno,
    /// research R3).
    /// </summary>
    public decimal Debitos { get; private set; }

    /// <summary>Créditos de estorno na fatura, em valor absoluto.</summary>
    public decimal Creditos { get; private set; }

    /// <summary>Parte de <see cref="Debitos"/> que é juros (saldo anterior e juros dele): não consome limite (R2).</summary>
    public decimal JurosLancados { get; private set; }

    /// <summary><c>max(0, débitos − créditos)</c>; gravado e conferido pelo banco.</summary>
    public decimal Total { get; private set; }

    /// <summary>Principal quitado no pagamento (o que libera limite; R2).</summary>
    public decimal? ValorLiberado { get; private set; }

    /// <summary>Quando a fatura fechou sem valor a pagar (R3).</summary>
    public DateTimeOffset? EncerradaEm { get; private set; }

    public DateTimeOffset? LiberadaEm { get; private set; }

    public DateTimeOffset? PagaEm { get; private set; }

    public decimal? TaxaJurosMensal { get; private set; }

    public int? DiasAtraso { get; private set; }

    public decimal? Juros { get; private set; }

    public decimal? ValorPago { get; private set; }

    public Guid? ChaveIdempotencia { get; private set; }

    /// <summary>Paga antes do fechamento (adiantamento, specs/026-parcelamento-compras, FR-016): nunca é liberada nem vence.</summary>
    public bool Adiantada => PagaEm is not null && LiberadaEm is null;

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
            Debitos = 0.00m,
            Creditos = 0.00m,
            JurosLancados = 0.00m,
            Total = 0.00m,
        };
    }

    /// <summary>Situação no dia (Brasília).</summary>
    public SituacaoFatura Situacao(DateOnly hoje)
    {
        if (EncerradaEm is not null)
        {
            return SituacaoFatura.Encerrada;
        }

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

        return Registrar(LancamentoFatura.De(compra, this, numeroParcela, valor, agora));
    }

    /// <summary>
    /// Soma um lançamento já criado nesta fatura (specs/027-pagamento-parcial-estorno, research R3): <c>Compra</c>,
    /// <c>SaldoAnterior</c>, <c>JurosSaldoAnterior</c> e <c>CreditoTransferido</c> somam nos débitos (e a parte de juros
    /// em <see cref="JurosLancados"/>); <c>Estorno</c> subtrai dos débitos; <c>CreditoEstorno</c> soma o valor absoluto nos
    /// créditos. Só antes da liberação, do pagamento e do encerramento.
    /// </summary>
    internal LancamentoFatura Registrar(LancamentoFatura lancamento)
    {
        ArgumentNullException.ThrowIfNull(lancamento);
        if (lancamento.FaturaId != Id)
        {
            throw new InvalidOperationException("O lançamento é de outra fatura.");
        }

        if (LiberadaEm is not null)
        {
            throw new InvalidOperationException("Fatura já liberada não recebe lançamentos.");
        }

        if (PagaEm is not null)
        {
            throw new InvalidOperationException("Fatura paga não recebe lançamentos.");
        }

        if (EncerradaEm is not null)
        {
            throw new InvalidOperationException("Fatura encerrada não recebe lançamentos.");
        }

        switch (lancamento.Tipo)
        {
            case TipoLancamentoFatura.Estorno:
                if (Debitos + lancamento.Valor < JurosLancados)
                {
                    throw new InvalidOperationException("O abatimento passa do principal da fatura.");
                }

                Debitos = Dinheiro.NormalizarEscala(Debitos + lancamento.Valor);
                break;
            case TipoLancamentoFatura.CreditoEstorno:
                Creditos = Dinheiro.NormalizarEscala(Creditos - lancamento.Valor);
                break;
            default:
                Debitos = Dinheiro.NormalizarEscala(Debitos + lancamento.Valor);
                JurosLancados = Dinheiro.NormalizarEscala(JurosLancados + lancamento.ValorJuros);
                break;
        }

        Total = Math.Max(0.00m, Dinheiro.NormalizarEscala(Debitos - Creditos));
        return lancamento;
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

        if (EncerradaEm is not null || Total <= 0)
        {
            throw new InvalidOperationException("Fatura sem valor a pagar é encerrada, não liberada (specs/027-pagamento-parcial-estorno, R3).");
        }

        LiberadaEm = agora;
        if (hoje > Vencimento)
        {
            Vencimento = hoje;
        }
    }

    /// <summary>
    /// Encerra a fatura que fechou sem valor a pagar (specs/027-pagamento-parcial-estorno, research R3): não é liberada,
    /// não vence e sai das consultas da rotina diária.
    /// </summary>
    public void Encerrar(DateOnly hoje, DateTimeOffset agora)
    {
        if (hoje <= Fechamento)
        {
            throw new InvalidOperationException("A fatura só pode ser encerrada depois do fechamento.");
        }

        if (LiberadaEm is not null || PagaEm is not null || EncerradaEm is not null)
        {
            throw new InvalidOperationException("Só se encerra fatura fechada, não liberada e não paga.");
        }

        if (Total != 0)
        {
            throw new InvalidOperationException("Só se encerra fatura sem valor a pagar.");
        }

        EncerradaEm = agora;
    }

    /// <summary>Valor a pagar no dia, com juros se vencida; só para fatura liberada e não paga.</summary>
    public PagamentoFatura CalcularPagamento(DateOnly hoje, decimal taxaJurosMensal)
    {
        var dias = Math.Max(0, hoje.DayNumber - Vencimento.DayNumber);
        return new PagamentoFatura(Total, dias, JurosAtraso.Calcular(Total, taxaJurosMensal, dias));
    }

    /// <summary>
    /// Se a fatura aberta pode ser paga antes do fechamento (specs/026-parcelamento-compras, FR-016, FR-016a): precisa ter
    /// valor e o cartão não pode ter fatura vencida sem pagamento.
    /// </summary>
    public AdiantamentoFatura PodeAdiantar(DateOnly hoje, bool existeVencida) =>
        Situacao(hoje) != SituacaoFatura.Aberta ? new(false, AdiantamentoFatura.NaoAberta)
        : Total <= 0 ? new(false, AdiantamentoFatura.SemValor)
        : existeVencida ? new(false, AdiantamentoFatura.VencidaPendente)
        : AdiantamentoFatura.Permitido;

    /// <summary>
    /// Paga o total: liberada (disponível ou vencida, com juros de atraso) ou, antes do fechamento, aberta com valor e sem
    /// fatura vencida no cartão (adiantamento, sem juros; specs/026-parcelamento-compras, FR-016, FR-016a).
    /// </summary>
    public Resultado<PagamentoFatura> Pagar(DateOnly hoje, decimal taxaJurosMensal, Guid chaveIdempotencia, DateTimeOffset agora, bool existeVencida = false)
    {
        var situacao = Situacao(hoje);
        if (situacao == SituacaoFatura.Aberta)
        {
            var adiantamento = PodeAdiantar(hoje, existeVencida);
            if (!adiantamento.Disponivel)
            {
                return Resultado.Falha<PagamentoFatura>(
                    adiantamento.Motivo == AdiantamentoFatura.VencidaPendente ? ErrosFatura.VencidaPendente : ErrosFatura.NaoDisponivel);
            }
        }
        else if (situacao is not (SituacaoFatura.Disponivel or SituacaoFatura.Vencida))
        {
            return Resultado.Falha<PagamentoFatura>(ErrosFatura.NaoDisponivel);
        }

        var pagamento = situacao == SituacaoFatura.Aberta ? new PagamentoFatura(Total, 0, 0.00m) : CalcularPagamento(hoje, taxaJurosMensal);
        PagaEm = agora;
        TaxaJurosMensal = taxaJurosMensal;
        DiasAtraso = pagamento.DiasAtraso;
        Juros = pagamento.Juros;
        ValorPago = pagamento.ValorAPagar;
        ValorLiberado = pagamento.Total;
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
