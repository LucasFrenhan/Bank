using Bank.SharedKernel;

namespace Bank.Modulos.Transferencias.Contratos;

/// <summary>Identificador de uma transferência (UUIDv7; specs/020-modulo-transferencias, research R6).</summary>
public readonly record struct TransferenciaId(Guid Valor) : IIdentificador<TransferenciaId>
{
    public static TransferenciaId De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static TransferenciaId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}
