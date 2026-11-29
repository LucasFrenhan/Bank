using Bank.Modulos.Contas.Application.Abstracoes;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Bank.SharedKernel;

namespace Bank.Modulos.Contas.Application.Movimentacoes;

/// <summary>
/// Débito e crédito pelo contrato de Contas, na unidade de trabalho de quem chama (constituição, Princípio IV;
/// specs/019-modulo-contas, FR-001 a FR-005; research R4): a regra de saldo fica na carteira; o lançamento entra no
/// contexto de dados e só é gravado na confirmação da unidade. A carteira é bloqueada (FOR UPDATE) no ponto em que o
/// débito ou o crédito é pedido, como antes da extração, salvo se já estiver bloqueada nesta transação.
/// </summary>
internal sealed class MovimentacaoContas(ICarteiraRepositorio carteiras) : IMovimentacaoContas
{
    public async Task<IReadOnlyList<CarteiraBloqueada>> BloquearAsync(IReadOnlyCollection<CarteiraId> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ExigirTransacao();

        var bloqueadas = await carteiras.BloquearAsync(ids, cancellationToken);
        return [.. bloqueadas.Select(c => new CarteiraBloqueada(c.Id, c.UsuarioId, c.Saldo))];
    }

    public async Task<Resultado> DebitarAsync(Movimentacao movimentacao, CancellationToken cancellationToken)
    {
        var carteira = await BloquearParaAsync(movimentacao, cancellationToken);

        var debito = carteira.Debitar(movimentacao.Valor, movimentacao.Em);
        if (!debito.Sucesso)
        {
            return debito;
        }

        carteiras.Adicionar(Lancamento.DeMovimentacao(movimentacao, DirecaoLancamento.Saida));
        return Resultado.Ok();
    }

    public async Task CreditarAsync(Movimentacao movimentacao, CancellationToken cancellationToken)
    {
        var carteira = await BloquearParaAsync(movimentacao, cancellationToken);

        carteira.Creditar(movimentacao.Valor, movimentacao.Em);
        carteiras.Adicionar(Lancamento.DeMovimentacao(movimentacao, DirecaoLancamento.Entrada));
    }

    private async Task<Carteira> BloquearParaAsync(Movimentacao movimentacao, CancellationToken cancellationToken)
    {
        Validar(movimentacao);
        ExigirTransacao();

        return carteiras.JaBloqueada(movimentacao.CarteiraId)
            ?? (await carteiras.BloquearAsync([movimentacao.CarteiraId], cancellationToken)).SingleOrDefault()
            ?? throw new InvalidOperationException("A carteira não foi encontrada para bloqueio.");
    }

    private void ExigirTransacao()
    {
        if (!carteiras.EmTransacao)
        {
            throw new InvalidOperationException("A movimentação de Contas exige uma unidade de trabalho iniciada.");
        }
    }

    /// <summary>Violações são erro de programação de quem chama (contracts/contrato-publico-contas.md).</summary>
    private static void Validar(Movimentacao movimentacao)
    {
        ArgumentNullException.ThrowIfNull(movimentacao);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(movimentacao.Valor, nameof(movimentacao));
        if (!Dinheiro.TemAteDuasCasas(movimentacao.Valor))
        {
            throw new ArgumentException("O valor da movimentação deve ter no máximo 2 casas decimais.", nameof(movimentacao));
        }

        if (movimentacao.Tipo == TipoLancamento.Abertura)
        {
            throw new ArgumentException("A abertura não é uma movimentação.", nameof(movimentacao));
        }

        if (movimentacao.Descricao?.Length > Movimentacao.TamanhoMaximoDescricao)
        {
            throw new ArgumentException(
                $"A descrição tem no máximo {Movimentacao.TamanhoMaximoDescricao} caracteres.", nameof(movimentacao));
        }
    }
}
