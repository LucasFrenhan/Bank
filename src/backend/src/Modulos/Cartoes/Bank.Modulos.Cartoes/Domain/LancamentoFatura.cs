using System.Globalization;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Item imutável da fatura, com o estabelecimento e o valor (specs/014-cartao-credito-cobrancas, FR-026). Numa compra
/// parcelada, cada parcela é um lançamento na fatura da sua competência (specs/026-parcelamento-compras, research R2).
/// Desde a specs/027-pagamento-parcial-estorno (research R2, R3; data-model §1) há também saldo anterior, juros do saldo
/// anterior, estorno e créditos; cada tipo tem a sua fábrica e as suas regras.
/// </summary>
internal sealed class LancamentoFatura
{
    /// <summary>Estabelecimento dos lançamentos do próprio banco (saldo anterior e juros).</summary>
    public const string EstabelecimentoBanco = "One Bank";

    private LancamentoFatura()
    {
    }

    public LancamentoFaturaId Id { get; private set; }

    public FaturaId FaturaId { get; private set; }

    public TipoLancamentoFatura Tipo { get; private set; }

    /// <summary>Compra de origem; nula só no saldo anterior e nos juros dele.</summary>
    public CompraCartaoId? CompraId { get; private set; }

    /// <summary>Estorno de origem, no abatimento e nos créditos.</summary>
    public EstornoId? EstornoId { get; private set; }

    /// <summary>Fatura paga parcialmente de onde veio o saldo anterior e os juros.</summary>
    public FaturaId? FaturaOrigemId { get; private set; }

    /// <summary>Crédito de que a sobra veio (transferência e crédito na fatura seguinte).</summary>
    public LancamentoFaturaId? LancamentoOrigemId { get; private set; }

    /// <summary>Taxa mensal, só nos juros do saldo anterior.</summary>
    public decimal? TaxaPercentual { get; private set; }

    /// <summary>Parte do valor que é juros (0 a |valor|): não consome limite.</summary>
    public decimal ValorJuros { get; private set; }

    public string Estabelecimento { get; private set; } = string.Empty;

    public string Descricao { get; private set; } = string.Empty;

    /// <summary>Valor desta parcela (na compra à vista, o valor da compra); negativo no estorno e no crédito.</summary>
    public decimal Valor { get; private set; }

    /// <summary>1 a <see cref="QuantidadeParcelas"/>.</summary>
    public short NumeroParcela { get; private set; }

    /// <summary>1 na compra à vista.</summary>
    public short QuantidadeParcelas { get; private set; }

    public DateOnly DataCompra { get; private set; }

    public DateTimeOffset LancadoEm { get; private set; }

    /// <summary>Estorno ou crédito de estorno: reduz o que a fatura cobra.</summary>
    public bool Credito => Tipo is TipoLancamentoFatura.Estorno or TipoLancamentoFatura.CreditoEstorno;

    internal static LancamentoFatura De(CompraCartao compra, Fatura fatura, int numeroParcela, decimal valor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(compra);
        ArgumentNullException.ThrowIfNull(fatura);
        return Validado(new()
        {
            Id = LancamentoFaturaId.Novo(agora),
            FaturaId = fatura.Id,
            Tipo = TipoLancamentoFatura.Compra,
            CompraId = compra.Id,
            Estabelecimento = compra.Estabelecimento,
            Descricao = compra.Descricao,
            Valor = valor,
            NumeroParcela = (short)numeroParcela,
            QuantidadeParcelas = (short)compra.Parcelas,
            DataCompra = compra.DataCompra,
            LancadoEm = agora,
        });
    }

    /// <summary>Restante de um pagamento parcial; <paramref name="valorJuros"/> é a parte dele que eram juros não pagos.</summary>
    internal static LancamentoFatura SaldoAnterior(Fatura destino, Fatura origem, decimal valor, decimal valorJuros, DateOnly hoje, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(destino);
        ArgumentNullException.ThrowIfNull(origem);
        return Validado(DoBanco(destino, origem, TipoLancamentoFatura.SaldoAnterior, $"Saldo anterior da fatura {Rotulo(origem)}", valor, valorJuros, null, hoje, agora));
    }

    /// <summary>Juros de um mês sobre o saldo anterior, à taxa <paramref name="taxaPercentual"/>.</summary>
    internal static LancamentoFatura JurosSaldoAnterior(Fatura destino, Fatura origem, decimal valor, decimal taxaPercentual, DateOnly hoje, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(destino);
        ArgumentNullException.ThrowIfNull(origem);
        return Validado(DoBanco(destino, origem, TipoLancamentoFatura.JurosSaldoAnterior, $"Juros do saldo anterior da fatura {Rotulo(origem)}", valor, valor, taxaPercentual, hoje, agora));
    }

    /// <summary>Abatimento da parcela <paramref name="parcela"/> (um lançamento <c>Compra</c>) na fatura dela, ainda aberta.</summary>
    internal static LancamentoFatura Estorno(Fatura fatura, LancamentoFatura parcela, EstornoId estorno, DateTimeOffset agora) =>
        DaParcela(fatura, parcela, estorno, TipoLancamentoFatura.Estorno, agora);

    /// <summary>Crédito da parcela <paramref name="parcela"/> (um lançamento <c>Compra</c>) numa fatura não paga.</summary>
    internal static LancamentoFatura CreditoEstorno(Fatura fatura, LancamentoFatura parcela, EstornoId estorno, DateTimeOffset agora) =>
        DaParcela(fatura, parcela, estorno, TipoLancamentoFatura.CreditoEstorno, agora);

    /// <summary>Sai da fatura de <paramref name="credito"/> a parte <paramref name="valor"/> que não foi usada.</summary>
    internal static LancamentoFatura CreditoTransferido(Fatura origem, LancamentoFatura credito, decimal valor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(credito);
        if (credito.Tipo != TipoLancamentoFatura.CreditoEstorno || credito.FaturaId != origem.Id)
        {
            throw new ArgumentException("Só se transfere um crédito de estorno da própria fatura.", nameof(credito));
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(valor, -credito.Valor);
        return Validado(Copia(credito, origem, TipoLancamentoFatura.CreditoTransferido, valor, credito.Id, agora));
    }

    /// <summary>Entra na fatura seguinte, como crédito, a sobra transferida de <paramref name="credito"/>.</summary>
    internal static LancamentoFatura CreditoRecebido(Fatura destino, LancamentoFatura credito, decimal valor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(destino);
        ArgumentNullException.ThrowIfNull(credito);
        if (credito.Tipo != TipoLancamentoFatura.CreditoEstorno)
        {
            throw new ArgumentException("A sobra vem de um crédito de estorno.", nameof(credito));
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(valor, -credito.Valor);
        return Validado(Copia(credito, destino, TipoLancamentoFatura.CreditoEstorno, -valor, credito.Id, agora));
    }

    private static LancamentoFatura DaParcela(Fatura fatura, LancamentoFatura parcela, EstornoId estorno, TipoLancamentoFatura tipo, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(fatura);
        ArgumentNullException.ThrowIfNull(parcela);
        if (parcela.Tipo != TipoLancamentoFatura.Compra)
        {
            throw new ArgumentException("Só se estorna a parcela de uma compra.", nameof(parcela));
        }

        var lancamento = Copia(parcela, fatura, tipo, -parcela.Valor, null, agora);
        lancamento.EstornoId = estorno;
        return Validado(lancamento);
    }

    private static LancamentoFatura Copia(LancamentoFatura base_, Fatura fatura, TipoLancamentoFatura tipo, decimal valor, LancamentoFaturaId? origem, DateTimeOffset agora) => new()
    {
        Id = LancamentoFaturaId.Novo(agora),
        FaturaId = fatura.Id,
        Tipo = tipo,
        CompraId = base_.CompraId,
        EstornoId = base_.EstornoId,
        LancamentoOrigemId = origem,
        Estabelecimento = base_.Estabelecimento,
        Descricao = base_.Descricao,
        Valor = valor,
        NumeroParcela = base_.NumeroParcela,
        QuantidadeParcelas = base_.QuantidadeParcelas,
        DataCompra = base_.DataCompra,
        LancadoEm = agora,
    };

    private static LancamentoFatura DoBanco(
        Fatura destino, Fatura origem, TipoLancamentoFatura tipo, string descricao, decimal valor, decimal valorJuros, decimal? taxa, DateOnly hoje, DateTimeOffset agora) => new()
    {
        Id = LancamentoFaturaId.Novo(agora),
        FaturaId = destino.Id,
        Tipo = tipo,
        FaturaOrigemId = origem.Id,
        TaxaPercentual = taxa,
        ValorJuros = valorJuros,
        Estabelecimento = EstabelecimentoBanco,
        Descricao = descricao,
        Valor = valor,
        NumeroParcela = 1,
        QuantidadeParcelas = 1,
        DataCompra = hoje,
        LancadoEm = agora,
    };

    private static string Rotulo(Fatura fatura) =>
        string.Create(CultureInfo.InvariantCulture, $"{fatura.Competencia.Month:D2}/{fatura.Competencia.Year:D4}");

    /// <summary>As mesmas regras dos checks da tabela (data-model §1).</summary>
    private static LancamentoFatura Validado(LancamentoFatura l)
    {
        if (l.NumeroParcela < 1 || l.NumeroParcela > l.QuantidadeParcelas)
        {
            throw new ArgumentOutOfRangeException(nameof(l), "Parcela fora do plano.");
        }

        var negativo = l.Credito;
        if (negativo ? l.Valor >= 0 : l.Valor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(l), negativo ? "O estorno e o crédito são negativos." : "O valor deve ser maior que zero.");
        }

        var exigeCompra = l.Tipo is not (TipoLancamentoFatura.SaldoAnterior or TipoLancamentoFatura.JurosSaldoAnterior);
        if (exigeCompra != (l.CompraId is not null) || exigeCompra == (l.FaturaOrigemId is not null))
        {
            throw new ArgumentException("A compra é obrigatória, salvo no saldo anterior e nos juros, que exigem a fatura de origem.", nameof(l));
        }

        if ((l.Tipo == TipoLancamentoFatura.JurosSaldoAnterior) != (l.TaxaPercentual is not null) || l.TaxaPercentual is < 0 or > 100)
        {
            throw new ArgumentException("A taxa (0 a 100) só existe nos juros do saldo anterior.", nameof(l));
        }

        var exigeEstorno = l.Credito || l.Tipo == TipoLancamentoFatura.CreditoTransferido;
        if (exigeEstorno && l.EstornoId is null)
        {
            throw new ArgumentException("O estorno e os créditos exigem o estorno de origem.", nameof(l));
        }

        if (l.Tipo == TipoLancamentoFatura.CreditoTransferido && l.LancamentoOrigemId is null)
        {
            throw new ArgumentException("A transferência exige o crédito de origem.", nameof(l));
        }

        if (l.ValorJuros < 0 || l.ValorJuros > Math.Abs(l.Valor))
        {
            throw new ArgumentOutOfRangeException(nameof(l), "Os juros ficam entre 0 e o valor.");
        }

        return l;
    }
}
