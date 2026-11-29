using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Identificador de <see cref="AutorizacaoCartao"/>.</summary>
internal readonly record struct AutorizacaoCartaoId(Guid Valor) : IIdentificador<AutorizacaoCartaoId>
{
    public static AutorizacaoCartaoId De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static AutorizacaoCartaoId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}
