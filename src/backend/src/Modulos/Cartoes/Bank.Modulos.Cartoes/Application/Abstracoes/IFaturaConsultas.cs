using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Cartoes.Application.Abstracoes;

/// <summary>Parcela N de X de uma compra parcelada (specs/026-parcelamento-compras, FR-013).</summary>
internal sealed record ParcelaDoItem(int Numero, int Quantidade);

/// <summary>Parcelas seguintes da mesma compra: o valor e a quantidade das não pagas e quantas já foram adiantadas (FR-013).</summary>
internal sealed record RestanteDoItem(decimal Valor, int Parcelas, int ParcelasAdiantadas);

/// <param name="Parcela">Nula na compra à vista.</param>
/// <param name="Restante">Nulo na compra à vista.</param>
/// <param name="Tipo">Tipo do lançamento (specs/027-pagamento-parcial-estorno, research R3).</param>
/// <param name="TaxaPercentual">Só nos juros do saldo anterior.</param>
/// <param name="Estorno">Na compra com estorno, o estado do mais recente (specs/027-pagamento-parcial-estorno, contracts/bank-api.md).</param>
internal sealed record ItemFatura(
    string Estabelecimento,
    string Descricao,
    decimal Valor,
    DateOnly DataCompra,
    ParcelaDoItem? Parcela = null,
    RestanteDoItem? Restante = null,
    TipoLancamentoFatura Tipo = TipoLancamentoFatura.Compra,
    decimal? TaxaPercentual = null,
    SituacaoEstorno? Estorno = null);

/// <summary>Competência (primeiro dia do mês) e sequência de uma fatura (specs/029-notificacoes-frontend, R2).</summary>
internal sealed record PosicaoFatura(FaturaId Fatura, DateOnly Competencia, short Sequencia);

/// <summary>Leitura de faturas (specs/014-cartao-credito-cobrancas, US4).</summary>
internal interface IFaturaConsultas
{
    Task<IReadOnlyList<Fatura>> ListarAsync(CartaoId cartaoId, CancellationToken cancellationToken);

    Task<Fatura?> ObterAsync(CartaoId cartaoId, CompetenciaFatura competencia, short sequencia, CancellationToken cancellationToken);

    /// <summary>Há fatura liberada, não paga e vencida antes de hoje (specs/026-parcelamento-compras, FR-016a).</summary>
    Task<bool> ExisteVencidaAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken);

    /// <summary>
    /// Lançamentos por data da compra, do mais novo para o mais antigo; os parcelados com a parcela e o quanto falta
    /// (specs/026-parcelamento-compras, research R9).
    /// </summary>
    Task<IReadOnlyList<ItemFatura>> ListarLancamentosAsync(FaturaId faturaId, CancellationToken cancellationToken);

    /// <summary>
    /// Posição das faturas informadas que pertencem a cartões do titular, numa consulta sem rastreamento
    /// (specs/029-notificacoes-frontend, R2).
    /// </summary>
    Task<IReadOnlyList<PosicaoFatura>> LocalizarAsync(UsuarioId titular, IReadOnlyCollection<FaturaId> faturas, CancellationToken cancellationToken);
}
