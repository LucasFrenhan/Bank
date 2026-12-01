namespace Bandeira.Api.Domain;

/// <summary>
/// Autorização de compra (FR-004 a FR-007). A aprovada reserva o valor por <see cref="PrazoReserva"/>;
/// a confirmação do emissor a torna definitiva, e a rotina de expiração desfaz a que não for confirmada.
/// </summary>
internal sealed class AutorizacaoBandeira
{
    public const int TamanhoMaximoEstabelecimento = 120;

    /// <summary>14 min + até 60 s da rotina: limite de volta em até 15 min (SC-006).</summary>
    public static readonly TimeSpan PrazoReserva = TimeSpan.FromMinutes(14);

    private AutorizacaoBandeira()
    {
    }

    public AutorizacaoBandeiraId Id { get; private set; }

    /// <summary>Nulo quando o número não é de cartão registrado do emissor.</summary>
    public CartaoBandeiraId? CartaoId { get; private set; }

    public string Emissor { get; private set; } = string.Empty;

    public Guid ChaveIdempotencia { get; private set; }

    public string HashRequisicao { get; private set; } = string.Empty;

    public decimal Valor { get; private set; }

    public string Moeda { get; private set; } = CartaoBandeira.Moeda;

    public string Estabelecimento { get; private set; } = string.Empty;

    public short Parcelas { get; private set; }

    public ResultadoAutorizacao Resultado { get; private set; }

    /// <summary>Só na recusa.</summary>
    public string? Motivo { get; private set; }

    /// <summary>Só na aprovação.</summary>
    public string? CodigoAutorizacao { get; private set; }

    /// <summary>Só na aprovação.</summary>
    public EstadoReserva? Estado { get; private set; }

    public DateTimeOffset? ReservadaAte { get; private set; }

    public DateTimeOffset? ConfirmadaEm { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    /// <summary>Aprova e reserva o valor no cartão (o cartão precisa estar bloqueado por quem chama).</summary>
    public static AutorizacaoBandeira Aprovar(
        AutorizacaoBandeiraId id, CartaoBandeira cartao, string emissor, Guid chave, string hash,
        decimal valor, string estabelecimento, short parcelas, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        cartao.Reservar(valor);

        var autorizacao = Nova(id, cartao.Id, emissor, chave, hash, valor, estabelecimento, parcelas, agora);
        autorizacao.Resultado = ResultadoAutorizacao.Aprovada;
        autorizacao.CodigoAutorizacao = Domain.CodigoAutorizacao.Novo();
        autorizacao.Estado = EstadoReserva.Reservada;
        autorizacao.ReservadaAte = agora + PrazoReserva;
        return autorizacao;
    }

    /// <summary>Recusa sem mexer no limite.</summary>
    public static AutorizacaoBandeira Recusar(
        AutorizacaoBandeiraId id, CartaoBandeiraId? cartaoId, string emissor, Guid chave, string hash,
        decimal valor, string estabelecimento, short parcelas, string motivo, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);

        var autorizacao = Nova(id, cartaoId, emissor, chave, hash, valor, estabelecimento, parcelas, agora);
        autorizacao.Resultado = ResultadoAutorizacao.Recusada;
        autorizacao.Motivo = motivo;
        return autorizacao;
    }

    /// <summary>
    /// Confirma a reserva (FR-007, FR-020): repetir não tem efeito; depois de desfeita, consome de
    /// novo sem checar o limite (confirmação tardia, R4). O cartão precisa estar bloqueado.
    /// </summary>
    public EfeitoConfirmacao Confirmar(CartaoBandeira cartao, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        if (Resultado != ResultadoAutorizacao.Aprovada)
        {
            throw new InvalidOperationException("Uma autorização recusada não pode ser confirmada.");
        }

        VerificarCartao(cartao);
        switch (Estado)
        {
            case EstadoReserva.Confirmada:
                return EfeitoConfirmacao.JaConfirmada;
            case EstadoReserva.Desfeita:
                cartao.Consumir(Valor);
                Estado = EstadoReserva.Confirmada;
                ConfirmadaEm = agora;
                return EfeitoConfirmacao.Tardia;
            default:
                Estado = EstadoReserva.Confirmada;
                ConfirmadaEm = agora;
                return EfeitoConfirmacao.Confirmada;
        }
    }

    /// <summary>Desfaz a reserva vencida e devolve o limite; falso se não estava reservada. O cartão precisa estar bloqueado.</summary>
    public bool Desfazer(CartaoBandeira cartao)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        if (Estado != EstadoReserva.Reservada)
        {
            return false;
        }

        VerificarCartao(cartao);
        cartao.Liberar(Valor);
        Estado = EstadoReserva.Desfeita;
        return true;
    }

    private void VerificarCartao(CartaoBandeira cartao)
    {
        if (CartaoId != cartao.Id)
        {
            throw new InvalidOperationException("O cartão não é o da autorização.");
        }
    }

    private static AutorizacaoBandeira Nova(
        AutorizacaoBandeiraId id, CartaoBandeiraId? cartaoId, string emissor, Guid chave, string hash,
        decimal valor, string estabelecimento, short parcelas, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(emissor);
        if (valor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(valor), "O valor precisa ser positivo.");
        }

        if (parcelas < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(parcelas), "Pelo menos uma parcela.");
        }

        return new AutorizacaoBandeira
        {
            Id = id,
            CartaoId = cartaoId,
            Emissor = emissor,
            ChaveIdempotencia = chave,
            HashRequisicao = hash,
            Valor = valor,
            Estabelecimento = estabelecimento,
            Parcelas = parcelas,
            CriadaEm = agora,
        };
    }
}
