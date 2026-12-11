namespace Bandeira.Api.Domain;

/// <summary>Quem pediu o estorno (specs/027-pagamento-parcial-estorno, data-model §4).</summary>
internal enum OrigemEstornoBandeira
{
    Emissor,
    Operador,
}

internal enum SituacaoEstornoBandeira
{
    Pendente,
    Aprovado,
    Recusado,
}

/// <summary>Efeito de uma decisão: a decisão é imutável, e repetir a mesma não muda nada.</summary>
internal enum EfeitoDecisaoEstorno
{
    Decidido,
    Repetido,
    JaDecidido,
}

/// <summary>
/// Estorno de uma compra confirmada (specs/027-pagamento-parcial-estorno, FR-012a; research R7; data-model §4). O emissor
/// pede e o estorno fica <c>pendente</c> até o operador ou a rotina decidir; o operador também inicia um estorno já
/// aprovado. Há no máximo um pendente ou aprovado por autorização. A bandeira não mexe no limite aqui: o emissor libera
/// depois, com <c>POST /v1/cartoes/{id}/liberacoes</c> (R4).
/// </summary>
internal sealed class EstornoBandeira
{
    public const int TamanhoMaximoMotivo = 200;

    private EstornoBandeira()
    {
    }

    public EstornoBandeiraId Id { get; private set; }

    public AutorizacaoBandeiraId AutorizacaoId { get; private set; }

    public CartaoBandeiraId CartaoId { get; private set; }

    public string Emissor { get; private set; } = string.Empty;

    public OrigemEstornoBandeira Origem { get; private set; }

    /// <summary><c>Idempotency-Key</c> do emissor (o id do estorno no emissor); nula quando o operador inicia.</summary>
    public Guid? ChaveIdempotencia { get; private set; }

    /// <summary>O valor da autorização: o estorno é sempre total.</summary>
    public decimal Valor { get; private set; }

    public SituacaoEstornoBandeira Situacao { get; private set; }

    /// <summary>Só na recusa.</summary>
    public string? Motivo { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset? DecididoEm { get; private set; }

    public bool Ativo => Situacao is SituacaoEstornoBandeira.Pendente or SituacaoEstornoBandeira.Aprovado;

    /// <summary>Só compra aprovada e confirmada pode ser estornada.</summary>
    public static bool Estornavel(AutorizacaoBandeira autorizacao)
    {
        ArgumentNullException.ThrowIfNull(autorizacao);
        return autorizacao is { Resultado: ResultadoAutorizacao.Aprovada, Estado: EstadoReserva.Confirmada, CartaoId: not null };
    }

    /// <summary>Pedido do emissor: fica pendente.</summary>
    public static EstornoBandeira PeloEmissor(EstornoBandeiraId id, AutorizacaoBandeira autorizacao, Guid chave, DateTimeOffset agora)
    {
        var estorno = Novo(id, autorizacao, OrigemEstornoBandeira.Emissor, agora);
        estorno.ChaveIdempotencia = chave;
        estorno.Situacao = SituacaoEstornoBandeira.Pendente;
        return estorno;
    }

    /// <summary>Iniciado pelo operador: já nasce aprovado.</summary>
    public static EstornoBandeira PeloOperador(EstornoBandeiraId id, AutorizacaoBandeira autorizacao, DateTimeOffset agora)
    {
        var estorno = Novo(id, autorizacao, OrigemEstornoBandeira.Operador, agora);
        estorno.Situacao = SituacaoEstornoBandeira.Aprovado;
        estorno.DecididoEm = agora;
        return estorno;
    }

    public EfeitoDecisaoEstorno Aprovar(DateTimeOffset agora) => Situacao switch
    {
        SituacaoEstornoBandeira.Aprovado => EfeitoDecisaoEstorno.Repetido,
        SituacaoEstornoBandeira.Recusado => EfeitoDecisaoEstorno.JaDecidido,
        _ => Decidir(SituacaoEstornoBandeira.Aprovado, motivo: null, agora),
    };

    /// <summary>Recusa com motivo de 1 a <see cref="TamanhoMaximoMotivo"/> caracteres.</summary>
    public EfeitoDecisaoEstorno Recusar(string motivo, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        if (motivo.Length > TamanhoMaximoMotivo)
        {
            throw new ArgumentOutOfRangeException(nameof(motivo), $"O motivo tem no máximo {TamanhoMaximoMotivo} caracteres.");
        }

        return Situacao switch
        {
            SituacaoEstornoBandeira.Recusado => EfeitoDecisaoEstorno.Repetido,
            SituacaoEstornoBandeira.Aprovado => EfeitoDecisaoEstorno.JaDecidido,
            _ => Decidir(SituacaoEstornoBandeira.Recusado, motivo, agora),
        };
    }

    private EfeitoDecisaoEstorno Decidir(SituacaoEstornoBandeira situacao, string? motivo, DateTimeOffset agora)
    {
        Situacao = situacao;
        Motivo = motivo;
        DecididoEm = agora;
        return EfeitoDecisaoEstorno.Decidido;
    }

    private static EstornoBandeira Novo(EstornoBandeiraId id, AutorizacaoBandeira autorizacao, OrigemEstornoBandeira origem, DateTimeOffset agora)
    {
        if (!Estornavel(autorizacao))
        {
            throw new InvalidOperationException("Só uma compra aprovada e confirmada pode ser estornada.");
        }

        return new EstornoBandeira
        {
            Id = id,
            AutorizacaoId = autorizacao.Id,
            CartaoId = autorizacao.CartaoId!.Value,
            Emissor = autorizacao.Emissor,
            Origem = origem,
            Valor = autorizacao.Valor,
            CriadoEm = agora,
        };
    }
}

/// <summary>
/// Aviso de decisão de um estorno para o emissor (research R6): guardado até o emissor confirmar o recebimento, um por
/// estorno. O tipo vem da decisão do estorno, que não muda.
/// </summary>
internal sealed class AvisoEstorno
{
    private AvisoEstorno()
    {
    }

    public AvisoEstornoId Id { get; private set; }

    public EstornoBandeiraId EstornoId { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset? RecebidoEm { get; private set; }

    public static AvisoEstorno Para(EstornoBandeira estorno, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(estorno);
        if (estorno.Situacao == SituacaoEstornoBandeira.Pendente)
        {
            throw new InvalidOperationException("Só um estorno decidido gera aviso.");
        }

        return new AvisoEstorno { Id = AvisoEstornoId.Novo(agora), EstornoId = estorno.Id, CriadoEm = agora };
    }

    /// <summary>Marca como recebido; falso se já estava.</summary>
    public bool ConfirmarRecebimento(DateTimeOffset agora)
    {
        if (RecebidoEm is not null)
        {
            return false;
        }

        RecebidoEm = agora;
        return true;
    }
}
