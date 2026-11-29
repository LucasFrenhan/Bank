using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Cobrança à qual uma autorização ou compra se refere, guardada sem chave estrangeira (specs/021-modulo-cartoes,
/// FR-008; research R3). Cartões não conhece o identificador nem a entidade de Cobranças.
/// </summary>
public readonly record struct ReferenciaCobranca(Guid Valor) : IIdentificador<ReferenciaCobranca>
{
    public static ReferenciaCobranca De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static ReferenciaCobranca Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}
