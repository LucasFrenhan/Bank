using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Contas.Domain.Carteiras;

/// <summary>Identificador de uma <see cref="Divida"/>.</summary>
internal readonly record struct DividaId(Guid Valor) : IIdentificador<DividaId>
{
    public static DividaId De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static DividaId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}

/// <summary>Identificador de um <see cref="PagamentoDivida"/>; é a origem do lançamento de quitação.</summary>
internal readonly record struct PagamentoDividaId(Guid Valor) : IIdentificador<PagamentoDividaId>
{
    public static PagamentoDividaId De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static PagamentoDividaId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}

/// <summary>
/// Dívida da carteira (specs/027-pagamento-parcial-estorno, FR-020, FR-020a; research R9; data-model §3): o que um débito
/// obrigatório não encontrou no saldo. Os créditos seguintes a quitam, da mais antiga para a mais nova; sempre
/// <c>0 ≤ restante ≤ original</c>, e <see cref="QuitadaEm"/> existe se e só se o restante for zero. Uma por origem.
/// </summary>
internal sealed class Divida
{
    private Divida()
    {
    }

    public DividaId Id { get; private set; }

    public CarteiraId CarteiraId { get; private set; }

    public TipoOrigem TipoOrigem { get; private set; }

    public OrigemId OrigemId { get; private set; }

    public decimal ValorOriginal { get; private set; }

    public decimal ValorRestante { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public DateTimeOffset? QuitadaEm { get; private set; }

    public bool Quitada => ValorRestante == 0m;

    public static Divida Registrar(CarteiraId carteiraId, TipoOrigem tipoOrigem, OrigemId origemId, decimal valor, DateTimeOffset agora)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);
        if (!Dinheiro.TemAteDuasCasas(valor))
        {
            throw new ArgumentException("O valor da dívida deve ter no máximo 2 casas decimais.", nameof(valor));
        }

        return new Divida
        {
            Id = DividaId.Novo(agora),
            CarteiraId = carteiraId,
            TipoOrigem = tipoOrigem,
            OrigemId = origemId,
            ValorOriginal = Dinheiro.NormalizarEscala(valor),
            ValorRestante = Dinheiro.NormalizarEscala(valor),
            CriadaEm = agora,
        };
    }

    /// <summary>Paga até o restante; o pagamento é imutável e vira a origem do lançamento de quitação.</summary>
    public PagamentoDivida Pagar(decimal valor, DateTimeOffset agora)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);
        if (valor > ValorRestante)
        {
            throw new ArgumentOutOfRangeException(nameof(valor), valor, "O pagamento passa do restante da dívida.");
        }

        ValorRestante = Dinheiro.NormalizarEscala(ValorRestante - valor);
        if (ValorRestante == 0m)
        {
            QuitadaEm = agora;
        }

        return new PagamentoDivida(PagamentoDividaId.Novo(agora), Id, Dinheiro.NormalizarEscala(valor), agora);
    }
}

/// <summary>Pagamento de uma dívida (tabela <c>pagamentos_divida</c>, imutável).</summary>
internal sealed class PagamentoDivida
{
    private PagamentoDivida()
    {
    }

    public PagamentoDivida(PagamentoDividaId id, DividaId dividaId, decimal valor, DateTimeOffset pagoEm)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);
        Id = id;
        DividaId = dividaId;
        Valor = valor;
        PagoEm = pagoEm;
    }

    public PagamentoDividaId Id { get; private set; }

    public DividaId DividaId { get; private set; }

    public decimal Valor { get; private set; }

    public DateTimeOffset PagoEm { get; private set; }
}
