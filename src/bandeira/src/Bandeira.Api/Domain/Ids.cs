using Bandeira.Api.Domain.Comum;

namespace Bandeira.Api.Domain;

/// <summary>Id do cartão na bandeira (UUIDv7, gerado aqui); é o <c>cartaoId</c> do contrato.</summary>
internal readonly record struct CartaoBandeiraId(Guid Valor) : IIdentificador<CartaoBandeiraId>
{
    public static CartaoBandeiraId De(Guid valor) => new(valor);

    public static CartaoBandeiraId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}

/// <summary>Id da autorização (UUIDv7, gerado aqui); é o <c>autorizacaoId</c> do contrato.</summary>
internal readonly record struct AutorizacaoBandeiraId(Guid Valor) : IIdentificador<AutorizacaoBandeiraId>
{
    public static AutorizacaoBandeiraId De(Guid valor) => new(valor);

    public static AutorizacaoBandeiraId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}

/// <summary>Id da fatura no emissor (gerado por ele): só <see cref="De"/>.</summary>
internal readonly record struct FaturaEmissorId(Guid Valor) : IIdentificador<FaturaEmissorId>
{
    public static FaturaEmissorId De(Guid valor) => new(valor);

    public override string ToString() => Valor.ToString();
}

/// <summary>Id do estorno na bandeira (UUIDv7, gerado aqui); é o <c>estornoId</c> do contrato (specs/027-pagamento-parcial-estorno).</summary>
internal readonly record struct EstornoBandeiraId(Guid Valor) : IIdentificador<EstornoBandeiraId>
{
    public static EstornoBandeiraId De(Guid valor) => new(valor);

    public static EstornoBandeiraId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}

/// <summary>Id do aviso de decisão de estorno (UUIDv7, gerado aqui); é o <c>avisoId</c> do contrato.</summary>
internal readonly record struct AvisoEstornoId(Guid Valor) : IIdentificador<AvisoEstornoId>
{
    public static AvisoEstornoId De(Guid valor) => new(valor);

    public static AvisoEstornoId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}

/// <summary>Id da liberação de limite no emissor (gerado por ele): só <see cref="De"/>.</summary>
internal readonly record struct LiberacaoEmissorId(Guid Valor) : IIdentificador<LiberacaoEmissorId>
{
    public static LiberacaoEmissorId De(Guid valor) => new(valor);

    public override string ToString() => Valor.ToString();
}
