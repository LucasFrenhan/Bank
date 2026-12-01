using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Id do cartão na bandeira externa, gerado por ela no registro (specs/025-bandeira-externa, R3): só <see cref="De"/>.</summary>
internal readonly record struct CartaoBandeiraId(Guid Valor) : IIdentificador<CartaoBandeiraId>
{
    public static CartaoBandeiraId De(Guid valor) => new(valor);

    public override string ToString() => Valor.ToString();
}

/// <summary>Id da autorização (reserva) na bandeira externa, gerado por ela (specs/025-bandeira-externa, R4): só <see cref="De"/>.</summary>
internal readonly record struct AutorizacaoBandeiraId(Guid Valor) : IIdentificador<AutorizacaoBandeiraId>
{
    public static AutorizacaoBandeiraId De(Guid valor) => new(valor);

    public override string ToString() => Valor.ToString();
}
