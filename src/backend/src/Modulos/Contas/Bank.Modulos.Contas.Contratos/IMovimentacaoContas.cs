using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Contas.Contratos;

/// <summary>
/// Débito ou crédito numa carteira, com a origem da operação (specs/019-modulo-contas, FR-001; research R4). O tipo de
/// origem é derivado de <paramref name="Tipo"/>; <paramref name="Tipo"/> não pode ser <see cref="TipoLancamento.Abertura"/>.
/// </summary>
public sealed record Movimentacao(
    CarteiraId CarteiraId,
    decimal Valor,
    TipoLancamento Tipo,
    OrigemId OrigemId,
    string? Descricao,
    DateTimeOffset Em)
{
    /// <summary>Tamanho máximo da descrição de um lançamento (coluna <c>descricao</c>).</summary>
    public const int TamanhoMaximoDescricao = 200;
}

/// <summary>
/// Resultado de <see cref="IMovimentacaoContas.DebitarOuEndividarAsync"/> (specs/027-pagamento-parcial-estorno, R9): o que
/// saiu do saldo e o que ficou como dívida; somados, o valor pedido.
/// </summary>
public sealed record ResultadoDebito(decimal Debitado, decimal Divida);

/// <summary>Carteira bloqueada na transação de quem chamou.</summary>
public sealed record CarteiraBloqueada(CarteiraId CarteiraId, UsuarioId UsuarioId, decimal Saldo);

/// <summary>
/// Movimentação de saldo dentro da unidade de trabalho de quem chama (constituição, Princípio IV; specs/019-modulo-contas,
/// research R4): nada é gravado antes de <c>IUnidadeDeTrabalho.ConfirmarAsync</c>, e uma movimentação repetida (mesma
/// origem e direção) aparece na confirmação como duplicidade de <see cref="RestricoesContas.OrigemDuplicada"/>. Sem
/// unidade de trabalho iniciada, os métodos lançam <see cref="InvalidOperationException"/>.
/// </summary>
public interface IMovimentacaoContas
{
    /// <summary>Bloqueia (FOR UPDATE) em ordem de identificador; devolve só as carteiras que existem.</summary>
    Task<IReadOnlyList<CarteiraBloqueada>> BloquearAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken);

    /// <summary>
    /// Bloqueia a carteira, se preciso; falha com <see cref="ErrosContas.SaldoInsuficiente"/> sem alterar nada; senão
    /// debita e acrescenta o lançamento de saída.
    /// </summary>
    Task<Resultado> DebitarAsync(Movimentacao movimentacao, CancellationToken cancellationToken);

    /// <summary>
    /// Bloqueia a carteira, se preciso; credita e acrescenta o lançamento de entrada. Depois quita as dívidas abertas da
    /// carteira, da mais antiga para a mais nova, com um lançamento <see cref="TipoLancamento.QuitacaoDivida"/> por
    /// pagamento (specs/027-pagamento-parcial-estorno, FR-020a, R9).
    /// </summary>
    Task CreditarAsync(Movimentacao movimentacao, CancellationToken cancellationToken);

    /// <summary>
    /// Bloqueia a carteira, se preciso; debita o saldo que houver e registra o que faltar como dívida da carteira, com a
    /// origem da movimentação (specs/027-pagamento-parcial-estorno, FR-020, R9). Nunca falha por saldo.
    /// </summary>
    Task<ResultadoDebito> DebitarOuEndividarAsync(Movimentacao movimentacao, CancellationToken cancellationToken);
}
