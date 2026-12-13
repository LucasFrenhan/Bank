using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Consultas de Cartões usadas por outros contextos (specs/021-modulo-cartoes, FR-010; research R8). Contrato 1.3.0
/// (specs/028-notificacoes-clientes, contracts/contratos-publicos.md): acréscimo de <see cref="PossuiCartaoAtivoAsync"/>.
/// </summary>
public interface IConsultasCartoes
{
    /// <summary>Bandeira do catálogo (Visa, Mastercard), sem acesso ao banco; nula se o código não existir.</summary>
    BandeiraResposta? ObterBandeira(string codigo);

    /// <summary>
    /// Verdadeiro se o usuário tem cartão registrado na bandeira (estado Ativo) e dentro da validade no dia de Brasília.
    /// Leitura sem rastreamento, sem transação (specs/028-notificacoes-clientes, R5).
    /// </summary>
    Task<bool> PossuiCartaoAtivoAsync(UsuarioId usuarioId, CancellationToken cancellationToken);
}
