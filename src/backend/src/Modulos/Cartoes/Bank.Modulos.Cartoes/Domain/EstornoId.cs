using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Identificador de <see cref="Estorno"/> (specs/027-pagamento-parcial-estorno, data-model §1).</summary>
internal readonly record struct EstornoId(Guid Valor) : IIdentificador<EstornoId>
{
    public static EstornoId De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static EstornoId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}
