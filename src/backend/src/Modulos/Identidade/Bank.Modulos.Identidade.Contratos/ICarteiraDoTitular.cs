using Bank.SharedKernel;

namespace Bank.Modulos.Identidade.Contratos;

/// <summary>
/// Porta implementada fora do módulo, pelo módulo Contas: identificador da carteira do titular para a claim
/// <c>carteira_id</c> (specs/018-modulo-identidade, research R5; specs/019-modulo-contas, research R9).
/// </summary>
public interface ICarteiraDoTitular
{
    /// <summary><c>null</c> se o usuário não tiver carteira.</summary>
    Task<Guid?> ObterCarteiraIdAsync(UsuarioId usuarioId, CancellationToken cancellationToken);
}
