using Bank.SharedKernel;

namespace Bank.Modulos.Notificacoes.Domain;

/// <summary>Identificador de uma <see cref="NotificacaoCliente"/> (specs/028-notificacoes-clientes, data-model §1).</summary>
internal readonly record struct NotificacaoClienteId(Guid Valor) : IIdentificador<NotificacaoClienteId>
{
    public static NotificacaoClienteId De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static NotificacaoClienteId Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}
