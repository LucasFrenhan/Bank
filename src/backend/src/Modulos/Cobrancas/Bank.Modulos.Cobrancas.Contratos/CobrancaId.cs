using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Contratos;

/// <summary>
/// Identificador da cobrança, no contrato público de Cobranças (specs/022-modulo-cobrancas, research R3): usado pelo
/// consumidor de notificações de <c>cobranca.paga</c>.
/// </summary>
public readonly record struct CobrancaId(Guid Valor) : IIdentificador<CobrancaId>
{
    public static CobrancaId De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static CobrancaId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}
