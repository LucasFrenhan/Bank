using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Notificacoes.Application.Notificacoes;

/// <summary>
/// Destinatários de uma notificação precisam existir em Identidade (specs/011-notificacoes-auditoria, FR-006). Antes da
/// extração, a chave estrangeira para <c>usuarios</c> garantia isso no banco; sem chave entre schemas, a verificação é
/// pelo contrato (specs/018-modulo-identidade, research R7). A falha é a mesma de antes: exceção, nova tentativa e DLQ.
/// </summary>
internal static class DestinatariosNotificacao
{
    public static async Task GarantirExistemAsync(IConsultasIdentidade identidade, UsuarioId[] destinatarios, CancellationToken cancellationToken)
    {
        var encontrados = await identidade.ObterTitularesAsync(destinatarios, cancellationToken);
        if (destinatarios.Any(d => !encontrados.ContainsKey(d)))
        {
            throw new InvalidOperationException("Destinatário da notificação não existe em Identidade.");
        }
    }
}
