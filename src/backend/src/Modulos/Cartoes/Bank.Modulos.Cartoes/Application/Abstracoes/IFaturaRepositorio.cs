using Bank.Modulos.Cartoes.Domain;

namespace Bank.Modulos.Cartoes.Application.Abstracoes;

/// <summary>
/// Competência e sequência da fatura paga com uma chave de idempotência (specs/026-parcelamento-compras), com o valor pago
/// e se foi parcial (specs/027-pagamento-parcial-estorno, R1).
/// </summary>
internal sealed record FaturaPagaPorChave(CompetenciaFatura Competencia, short Sequencia, decimal ValorPago, bool Parcial);

/// <summary>Fatura não liberada nem paga e as compras legadas (aprovadas antes da spec 026) que faltam lançar nela.</summary>
internal sealed record FaturaAProcessar(Fatura Fatura, IReadOnlyList<CompraCartao> ComprasALancar);

/// <summary>
/// Persistência de faturas, sempre com o cartão bloqueado (specs/014-cartao-credito-cobrancas, US3 a US5;
/// research R5, R7).
/// </summary>
internal interface IFaturaRepositorio
{
    /// <summary>
    /// Fatura não paga da competência; se não houver, abre a sequência seguinte à maior existente (specs/026-parcelamento-compras,
    /// FR-018 a FR-020; research R4).
    /// </summary>
    Task<Fatura> ObterOuAbrirNaoPagaAsync(CartaoId cartaoId, CompetenciaFatura competencia, DateTimeOffset agora, CancellationToken cancellationToken);

    Task<Fatura?> ObterAsync(CartaoId cartaoId, CompetenciaFatura competencia, short sequencia, CancellationToken cancellationToken);

    /// <summary>Competência e sequência da fatura paga com a chave, se houver.</summary>
    Task<FaturaPagaPorChave?> ObterPagaPorChaveAsync(CartaoId cartaoId, Guid chaveIdempotencia, CancellationToken cancellationToken);

    /// <summary>Há fatura liberada, não paga e vencida antes de hoje (FR-016).</summary>
    Task<bool> ExisteVencidaAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken);

    /// <summary>Cartões com compra legada de dia anterior a lançar ou fatura fechada não paga a liberar (FR-022).</summary>
    Task<IReadOnlyList<CartaoId>> ListarCartoesAProcessarAsync(DateOnly hoje, CancellationToken cancellationToken);

    Task<IReadOnlyList<FaturaAProcessar>> ListarNaoLiberadasAsync(CartaoId cartaoId, CancellationToken cancellationToken);

    /// <summary>Faturas liberadas, não pagas e vencidas antes de hoje, rastreadas (registro de cartão antigo, FR-015).</summary>
    Task<IReadOnlyList<Fatura>> ListarVencidasNaoPagasAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken);

    /// <summary>Cartões ativos com fatura vencida ainda não avisada à bandeira (specs/025-bandeira-externa, R7).</summary>
    Task<IReadOnlyList<CartaoId>> ListarCartoesComInadimplenciaAAvisarAsync(DateOnly hoje, CancellationToken cancellationToken);

    /// <summary>As faturas vencidas e ainda não avisadas do cartão, rastreadas; chame com o cartão bloqueado.</summary>
    Task<IReadOnlyList<Fatura>> ListarInadimplenciasAAvisarAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken);

    /// <summary>
    /// Cartões com fatura liberada, não paga, sem lembrete e que vence entre hoje e <paramref name="antecedenciaDias"/> dias
    /// corridos depois (specs/028-notificacoes-clientes, R4).
    /// </summary>
    Task<IReadOnlyList<CartaoId>> ListarCartoesComLembreteAEnviarAsync(DateOnly hoje, int antecedenciaDias, CancellationToken cancellationToken);

    /// <summary>As faturas do cartão com lembrete a enviar, rastreadas; chame com o cartão bloqueado.</summary>
    Task<IReadOnlyList<Fatura>> ListarLembretesAEnviarAsync(CartaoId cartaoId, DateOnly hoje, int antecedenciaDias, CancellationToken cancellationToken);

    /// <summary>
    /// As parcelas (lançamentos <c>Compra</c>) da compra com as faturas delas, rastreadas; chame com o cartão bloqueado
    /// (specs/027-pagamento-parcial-estorno, R3).
    /// </summary>
    Task<IReadOnlyList<ParcelaEstornada>> ListarParcelasAsync(CompraCartaoId compraId, CancellationToken cancellationToken);

    /// <summary>Os créditos de estorno da fatura, inclusive os acrescentados nesta unidade de trabalho (R3).</summary>
    Task<IReadOnlyList<LancamentoFatura>> ListarCreditosAsync(FaturaId faturaId, CancellationToken cancellationToken);

    void Adicionar(LancamentoFatura lancamento);
}
