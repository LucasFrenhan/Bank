using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Identificador público de uma fatura, para outros módulos (specs/029-notificacoes-frontend, contracts/bank-api.md §3).
/// Notificações o usa para localizar a fatura de uma notificação sem conhecer a entidade de Cartões.
/// </summary>
public readonly record struct ReferenciaFatura(Guid Valor) : IIdentificador<ReferenciaFatura>
{
    public static ReferenciaFatura De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static ReferenciaFatura Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}
