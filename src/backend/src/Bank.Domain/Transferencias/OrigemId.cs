using Bank.SharedKernel;

namespace Bank.Domain.Transferencias;

/// <summary>
/// Identificador da operação que gerou um <see cref="Lancamento"/> (transferência, fatura ou recebível), guardado sem
/// chave estrangeira em <c>origem_id</c> (specs/019-modulo-contas, FR-015; research R3). Tipado como as demais
/// referências entre agregados; o tipo da operação vem de <see cref="TipoOrigem"/>.
/// </summary>
public readonly record struct OrigemId(Guid Valor) : IIdentificador<OrigemId>
{
    public static OrigemId De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7 (exigido pelo contrato de identificador; a origem real vem da operação).</summary>
    public static OrigemId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}
