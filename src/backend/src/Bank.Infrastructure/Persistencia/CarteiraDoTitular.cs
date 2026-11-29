using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;

namespace Bank.Infrastructure.Persistencia;

/// <summary>
/// Porta de Identidade implementada pelo núcleo antigo (MOD-06; specs/018-modulo-identidade, research R5): a carteira do
/// titular para a claim <c>carteira_id</c>, consultada pelo identificador do usuário (índice ux_carteiras_usuario_id).
/// </summary>
internal sealed class CarteiraDoTitular(BankDbContext contexto) : ICarteiraDoTitular
{
    public Task<Guid?> ObterCarteiraIdAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        contexto.Carteiras
            .AsNoTracking()
            .Where(c => c.UsuarioId == usuarioId)
            .Select(c => (Guid?)c.Id.Valor)
            .SingleOrDefaultAsync(cancellationToken);
}
