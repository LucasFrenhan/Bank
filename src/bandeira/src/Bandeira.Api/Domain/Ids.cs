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
