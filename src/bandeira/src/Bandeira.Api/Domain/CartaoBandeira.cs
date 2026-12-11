namespace Bandeira.Api.Domain;

/// <summary>
/// Cartão registrado na bandeira, dono do limite (specs/025-bandeira-externa, FR-003 a FR-009;
/// data-model §2). Toda mudança de <see cref="LimiteUtilizado"/> acontece com o cartão bloqueado
/// (<c>SELECT ... FOR UPDATE</c>) e aumenta <see cref="VersaoLimite"/>.
/// </summary>
internal sealed class CartaoBandeira
{
    public const string Moeda = "BRL";
    public const int TamanhoMaximoEmissor = 30;

    private readonly List<FaturaEmAtraso> _faturasEmAtraso = [];

    private CartaoBandeira()
    {
    }

    public CartaoBandeiraId Id { get; private set; }

    public string Emissor { get; private set; } = string.Empty;

    /// <summary><c>Idempotency-Key</c> do registro, única por emissor.</summary>
    public Guid ChaveRegistro { get; private set; }

    public string HashRequisicaoRegistro { get; private set; } = string.Empty;

    /// <summary>HMAC-SHA256 do número; o número nunca é gravado.</summary>
    public string ImpressaoNumero { get; private set; } = string.Empty;

    public string UltimosDigitos { get; private set; } = string.Empty;

    public Rede Rede { get; private set; }

    /// <summary><c>MM/AA</c>.</summary>
    public string Validade { get; private set; } = string.Empty;

    public decimal LimiteTotal { get; private set; }

    /// <summary>Reservas ativas e compras confirmadas; passa do total só por confirmação tardia.</summary>
    public decimal LimiteUtilizado { get; private set; }

    public EstadoCartaoBandeira Estado { get; private set; }

    public long VersaoLimite { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public IReadOnlyCollection<FaturaEmAtraso> FaturasEmAtraso => _faturasEmAtraso;

    public decimal LimiteDisponivel => LimiteTotal - LimiteUtilizado;

    public bool Inadimplente => _faturasEmAtraso.Count > 0;

    /// <summary>Registra o cartão ativo, com versão 1 (FR-003; FR-015: cartões antigos chegam com consumo e faturas em atraso).</summary>
    public static CartaoBandeira Registrar(
        CartaoBandeiraId id,
        string emissor,
        Guid chaveRegistro,
        string hashRequisicao,
        string impressaoNumero,
        string ultimosDigitos,
        Rede rede,
        string validade,
        decimal limiteTotal,
        decimal limiteUtilizado,
        IEnumerable<FaturaEmissorId> faturasEmAtraso,
        DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(emissor);
        ArgumentNullException.ThrowIfNull(faturasEmAtraso);
        if (limiteTotal <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limiteTotal), "O limite total precisa ser positivo.");
        }

        if (limiteUtilizado < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limiteUtilizado), "O limite utilizado não pode ser negativo.");
        }

        var cartao = new CartaoBandeira
        {
            Id = id,
            Emissor = emissor,
            ChaveRegistro = chaveRegistro,
            HashRequisicaoRegistro = hashRequisicao,
            ImpressaoNumero = impressaoNumero,
            UltimosDigitos = ultimosDigitos,
            Rede = rede,
            Validade = validade,
            LimiteTotal = limiteTotal,
            LimiteUtilizado = limiteUtilizado,
            Estado = EstadoCartaoBandeira.Ativo,
            VersaoLimite = 1,
            CriadoEm = agora,
        };

        foreach (var fatura in faturasEmAtraso.Distinct())
        {
            cartao._faturasEmAtraso.Add(new FaturaEmAtraso(id, fatura, agora));
        }

        return cartao;
    }

    /// <summary>
    /// Decisão sobre uma compra (FR-004): não bloqueado → sem inadimplência → limite. O "registrado"
    /// é decidido antes, por quem procura o cartão. Nula = aprovada; <c>valor == disponível</c> aprova.
    /// </summary>
    public string? Decidir(decimal valor)
    {
        if (Estado == EstadoCartaoBandeira.Bloqueado)
        {
            return MotivoRecusaBandeira.CartaoBloqueado;
        }

        if (Inadimplente)
        {
            return MotivoRecusaBandeira.Inadimplencia;
        }

        return valor > LimiteDisponivel ? MotivoRecusaBandeira.LimiteInsuficiente : null;
    }

    /// <summary>Reserva o valor de uma compra aprovada (FR-006: só se couber).</summary>
    public void Reservar(decimal valor)
    {
        if (Decidir(valor) is { } motivo)
        {
            throw new InvalidOperationException($"Reserva recusada: {motivo}.");
        }

        Consumir(valor);
    }

    /// <summary>Consome sem checar o limite: confirmação tardia de uma reserva desfeita (R4).</summary>
    public void Consumir(decimal valor)
    {
        ValidarPositivo(valor);
        LimiteUtilizado += valor;
        VersaoLimite++;
    }

    /// <summary>Devolve ao limite (reserva expirada ou pagamento de fatura).</summary>
    public void Liberar(decimal valor)
    {
        ValidarPositivo(valor);
        if (valor > LimiteUtilizado)
        {
            throw new InvalidOperationException("A liberação passa do limite utilizado.");
        }

        LimiteUtilizado -= valor;
        VersaoLimite++;
    }

    /// <summary>Bloqueia o cartão. Sem rota nesta spec; existe para a decisão e os testes.</summary>
    public void Bloquear() => Estado = EstadoCartaoBandeira.Bloqueado;

    /// <summary>Marca a fatura em atraso; falso se já estava marcada.</summary>
    public bool MarcarInadimplencia(FaturaEmissorId faturaId, DateTimeOffset agora)
    {
        if (_faturasEmAtraso.Any(f => f.FaturaId == faturaId))
        {
            return false;
        }

        _faturasEmAtraso.Add(new FaturaEmAtraso(Id, faturaId, agora));
        return true;
    }

    /// <summary>Tira a fatura paga da inadimplência, se estava lá.</summary>
    public void RemoverInadimplencia(FaturaEmissorId faturaId) =>
        _faturasEmAtraso.RemoveAll(f => f.FaturaId == faturaId);

    private static void ValidarPositivo(decimal valor)
    {
        if (valor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(valor), "O valor precisa ser positivo.");
        }
    }
}

/// <summary>
/// Liberação de limite pedida pelo emissor depois de um estorno ou de uma apuração de créditos (specs/027-pagamento-parcial-estorno,
/// research R4); (<c>cartao_id</c>, <c>liberacao_id</c>) é a idempotência.
/// </summary>
internal sealed class LiberacaoLimite
{
    private LiberacaoLimite()
    {
    }

    public LiberacaoLimite(CartaoBandeiraId cartaoId, LiberacaoEmissorId liberacaoId, decimal valor, DateTimeOffset recebidaEm)
    {
        if (valor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(valor), "O valor precisa ser positivo.");
        }

        CartaoId = cartaoId;
        LiberacaoId = liberacaoId;
        Valor = valor;
        RecebidaEm = recebidaEm;
    }

    public CartaoBandeiraId CartaoId { get; private set; }

    public LiberacaoEmissorId LiberacaoId { get; private set; }

    public decimal Valor { get; private set; }

    public DateTimeOffset RecebidaEm { get; private set; }
}
