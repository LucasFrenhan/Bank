using Bank.Modulos.Cartoes.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Estado do estorno (specs/027-pagamento-parcial-estorno, data-model §1). Gravado pelo nome.</summary>
internal enum SituacaoEstorno
{
    AguardandoBandeira = 1,
    Aprovado = 2,
    Recusado = 3,
    Expirado = 4,
}

/// <summary>Quem iniciou o estorno. Gravado pelo nome.</summary>
internal enum OrigemDoEstorno
{
    Cobrador = 1,
    Bandeira = 2,
}

/// <summary>
/// Estorno da compra inteira (specs/027-pagamento-parcial-estorno, FR-009 a FR-014, FR-019; research R5, R7; data-model
/// §1). Dono: Cartões. A decisão é imutável; a única volta é a aprovação tardia de um expirado.
/// </summary>
/// <remarks>
/// <code>
/// AguardandoBandeira ─► Aprovado
///         ├──► Recusado
///         └──► Expirado ──(aprovação tardia)──► Aprovado
/// </code>
/// </remarks>
internal sealed class Estorno
{
    public const int TamanhoMaximoMotivo = 200;

    private Estorno()
    {
    }

    public EstornoId Id { get; private set; }

    public CompraCartaoId CompraId { get; private set; }

    public CartaoId CartaoId { get; private set; }

    public ReferenciaCobranca CobrancaId { get; private set; }

    public OrigemDoEstorno Origem { get; private set; }

    public SituacaoEstorno Estado { get; private set; }

    /// <summary>Do cobrador; nula na origem <c>Bandeira</c>.</summary>
    public Guid? ChaveIdempotencia { get; private set; }

    /// <summary>Id do estorno na bandeira; nulo até ela aceitar o pedido.</summary>
    public EstornoBandeiraId? EstornoBandeiraId { get; private set; }

    /// <summary>Total da compra com juros.</summary>
    public decimal Valor { get; private set; }

    /// <summary>Só na recusa.</summary>
    public string? Motivo { get; private set; }

    public DateTimeOffset SolicitadoEm { get; private set; }

    /// <summary>Quando a bandeira aceitou o pedido; conta o prazo de expiração (R7).</summary>
    public DateTimeOffset? EnviadoEm { get; private set; }

    public DateTimeOffset? DecididoEm { get; private set; }

    /// <summary>Aguardando ou aprovado: impede um novo estorno da mesma compra (FR-014).</summary>
    public bool Ativo => Estado is SituacaoEstorno.AguardandoBandeira or SituacaoEstorno.Aprovado;

    /// <summary>Pedido do cobrador: aguarda a bandeira.</summary>
    public static Estorno PeloCobrador(CompraCartao compra, Guid chaveIdempotencia, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(compra);
        if (chaveIdempotencia == Guid.Empty)
        {
            throw new ArgumentException("A chave de idempotência é obrigatória.", nameof(chaveIdempotencia));
        }

        var estorno = Novo(compra, OrigemDoEstorno.Cobrador, agora);
        estorno.ChaveIdempotencia = chaveIdempotencia;
        estorno.Estado = SituacaoEstorno.AguardandoBandeira;
        return estorno;
    }

    /// <summary>Iniciado pela bandeira (FR-019): já nasce aprovado, com o id dela.</summary>
    public static Estorno PelaBandeira(CompraCartao compra, EstornoBandeiraId estornoBandeiraId, DateTimeOffset decididoEm, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(compra);
        var estorno = Novo(compra, OrigemDoEstorno.Bandeira, agora);
        estorno.EstornoBandeiraId = estornoBandeiraId;
        estorno.EnviadoEm = agora;
        estorno.Estado = SituacaoEstorno.Aprovado;
        estorno.DecididoEm = decididoEm;
        return estorno;
    }

    /// <summary>A bandeira aceitou o pedido. Repetir com o mesmo id não muda nada.</summary>
    public Resultado MarcarEnviado(EstornoBandeiraId estornoBandeiraId, DateTimeOffset agora)
    {
        if (EstornoBandeiraId is { } atual)
        {
            return atual == estornoBandeiraId ? Resultado.Ok() : Resultado.Falha(ErrosEstorno.OutroIdNaBandeira);
        }

        if (Estado != SituacaoEstorno.AguardandoBandeira)
        {
            return Resultado.Falha(ErrosEstorno.JaDecidido);
        }

        EstornoBandeiraId = estornoBandeiraId;
        EnviadoEm = agora;
        return Resultado.Ok();
    }

    /// <summary>
    /// Aprova o estorno aguardando ou, tardiamente, o expirado (R7). Repetir a aprovação não muda nada. Devolve se foi
    /// tardia.
    /// </summary>
    public Resultado<AprovacaoEstorno> Aprovar(DateTimeOffset decididoEm)
    {
        switch (Estado)
        {
            case SituacaoEstorno.Aprovado:
                return Resultado.Ok(new AprovacaoEstorno(Repetida: true, Tardia: false));
            case SituacaoEstorno.AguardandoBandeira:
            case SituacaoEstorno.Expirado:
                var tardia = Estado == SituacaoEstorno.Expirado;
                Estado = SituacaoEstorno.Aprovado;
                Motivo = null;
                DecididoEm = decididoEm;
                return Resultado.Ok(new AprovacaoEstorno(Repetida: false, Tardia: tardia));
            default:
                return Resultado.Falha<AprovacaoEstorno>(ErrosEstorno.JaDecidido);
        }
    }

    /// <summary>Recusa o estorno aguardando, com o motivo da bandeira. Repetir a recusa não muda nada.</summary>
    public Resultado<bool> Recusar(string motivo, DateTimeOffset decididoEm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        if (Estado == SituacaoEstorno.Recusado)
        {
            return Resultado.Ok(false);
        }

        if (Estado != SituacaoEstorno.AguardandoBandeira)
        {
            return Resultado.Falha<bool>(ErrosEstorno.JaDecidido);
        }

        Estado = SituacaoEstorno.Recusado;
        Motivo = motivo.Length > TamanhoMaximoMotivo ? motivo[..TamanhoMaximoMotivo] : motivo;
        DecididoEm = decididoEm;
        return Resultado.Ok(true);
    }

    /// <summary>Sem decisão da bandeira no prazo (R7). Só do estado aguardando.</summary>
    public Resultado Expirar(DateTimeOffset agora)
    {
        if (Estado != SituacaoEstorno.AguardandoBandeira)
        {
            return Resultado.Falha(ErrosEstorno.JaDecidido);
        }

        Estado = SituacaoEstorno.Expirado;
        DecididoEm = agora;
        return Resultado.Ok();
    }

    private static Estorno Novo(CompraCartao compra, OrigemDoEstorno origem, DateTimeOffset agora) => new()
    {
        Id = EstornoId.Novo(agora),
        CompraId = compra.Id,
        CartaoId = compra.CartaoId,
        CobrancaId = compra.CobrancaId,
        Origem = origem,
        Valor = compra.Total,
        SolicitadoEm = agora,
    };
}

/// <summary>Resultado da aprovação: repetida (já estava aprovado) e tardia (era expirado).</summary>
internal sealed record AprovacaoEstorno(bool Repetida, bool Tardia);
