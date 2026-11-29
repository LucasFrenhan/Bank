namespace Bank.Modulos.Contas.Contratos;

/// <summary>
/// Restrições de Contas que um caso de uso de outro contexto pode receber em <c>Confirmacao.Duplicidade</c>
/// (specs/019-modulo-contas, FR-003; clarificação de 2026-11-28).
/// </summary>
public static class RestricoesContas
{
    /// <summary>Uma movimentação com a mesma origem e direção já existe (ux_lancamentos_origem).</summary>
    public const string OrigemDuplicada = "ux_lancamentos_origem";
}
