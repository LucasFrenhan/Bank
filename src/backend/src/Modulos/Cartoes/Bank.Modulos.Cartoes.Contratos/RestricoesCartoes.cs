namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Restrições de Cartões que quem chama <see cref="IPagamentosCartoes.AutorizarAsync"/> pode receber na confirmação
/// (specs/021-modulo-cartoes, FR-019; research R6). O nome da restrição fica só aqui.
/// </summary>
public static class RestricoesCartoes
{
    /// <summary>Índice do pagamento aprovado por pagador e chave de idempotência (visível só ao módulo).</summary>
    internal const string IndicePagamentoAprovado = "ux_autorizacoes_cartao_chave";

    /// <summary>
    /// Verdadeiro quando a restrição violada na confirmação é a chave de pagamento aprovado (pagador + chave de
    /// idempotência).
    /// </summary>
    public static bool EhPagamentoDuplicado(string restricao) => restricao == IndicePagamentoAprovado;
}
