using Bank.SharedKernel;

namespace Bank.Modulos.Notificacoes.Domain;

/// <summary>
/// Id do recurso de uma <see cref="NotificacaoCliente"/> no módulo dono: transferência, cobrança ou fatura
/// (specs/028-notificacoes-clientes, data-model §1). Notificações só guarda o id que veio no evento; nunca o cria.
/// </summary>
internal readonly record struct RecursoNotificacaoId(Guid Valor) : IIdentificador<RecursoNotificacaoId>
{
    public static RecursoNotificacaoId De(Guid valor) => new(valor);

    public override string ToString() => Valor.ToString();
}
