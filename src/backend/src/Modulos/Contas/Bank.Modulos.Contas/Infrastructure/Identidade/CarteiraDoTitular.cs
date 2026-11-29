using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Contas.Infrastructure.Identidade;

/// <summary>
/// Porta de Identidade implementada por Contas (specs/018-modulo-identidade, research R5; specs/019-modulo-contas,
/// research R9): a carteira do titular para a claim <c>carteira_id</c>, consultada pelo identificador do usuário (índice
/// ux_carteiras_usuario_id).
/// </summary>
internal sealed class CarteiraDoTitular(ContasDbContext contexto) : ICarteiraDoTitular
{
    public Task<Guid?> ObterCarteiraIdAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        contexto.Carteiras
            .AsNoTracking()
            .Where(c => c.UsuarioId == usuarioId)
            .Select(c => (Guid?)c.Id.Valor)
            .SingleOrDefaultAsync(cancellationToken);
}
