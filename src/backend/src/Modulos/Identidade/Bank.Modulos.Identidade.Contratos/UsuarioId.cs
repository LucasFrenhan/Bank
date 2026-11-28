using Bank.SharedKernel;

namespace Bank.Modulos.Identidade.Contratos;

/// <summary>Identificador de um usuário de Identidade (contrato público; specs/018-modulo-identidade, research R4).</summary>
public readonly record struct UsuarioId(Guid Valor) : IIdentificador<UsuarioId>
{
    public static UsuarioId De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static UsuarioId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}
