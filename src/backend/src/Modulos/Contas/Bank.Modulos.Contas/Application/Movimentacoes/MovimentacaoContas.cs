using Bank.Modulos.Contas.Application.Abstracoes;
using Bank.Modulos.Contas.Application.Observabilidade;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Bank.SharedKernel;

namespace Bank.Modulos.Contas.Application.Movimentacoes;

/// <summary>
/// Débito e crédito pelo contrato de Contas, na unidade de trabalho de quem chama (constituição, Princípio IV;
/// specs/019-modulo-contas, FR-001 a FR-005; research R4): a regra de saldo fica na carteira; o lançamento entra no
/// contexto de dados e só é gravado na confirmação da unidade. A carteira é bloqueada (FOR UPDATE) no ponto em que o
/// débito ou o crédito é pedido, como antes da extração, salvo se já estiver bloqueada nesta transação. Com a carteira
/// bloqueada, o débito obrigatório deixa dívida e o crédito quita as dívidas abertas (specs/027-pagamento-parcial-estorno, R9).
/// </summary>
internal sealed class MovimentacaoContas(ICarteiraRepositorio carteiras, MetricasContas metricas) : IMovimentacaoContas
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
        await QuitarDividasAsync(carteira, movimentacao.Em, cancellationToken);
    }

    public async Task<ResultadoDebito> DebitarOuEndividarAsync(Movimentacao movimentacao, CancellationToken cancellationToken)
    {
        var carteira = await BloquearParaAsync(movimentacao, cancellationToken);

        var debitado = Math.Min(carteira.Saldo, movimentacao.Valor);
        if (debitado > 0)
        {
            var debito = carteira.Debitar(debitado, movimentacao.Em);
            if (!debito.Sucesso)
            {
                throw new InvalidOperationException("O débito do saldo disponível falhou.");
            }

            carteiras.Adicionar(Lancamento.DeMovimentacao(movimentacao with { Valor = debitado }, DirecaoLancamento.Saida));
        }

        var divida = Dinheiro.NormalizarEscala(movimentacao.Valor - debitado);
        if (divida > 0)
        {
            carteiras.Adicionar(Divida.Registrar(carteira.Id, Lancamento.OrigemDo(movimentacao.Tipo), movimentacao.OrigemId, divida, movimentacao.Em));
            metricas.DividaRegistrada();
        }

        return new ResultadoDebito(Dinheiro.NormalizarEscala(debitado), divida);
    }

    /// <summary>Com a carteira bloqueada, paga as dívidas abertas da mais antiga para a mais nova com o saldo (FR-020a).</summary>
    private async Task QuitarDividasAsync(Carteira carteira, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        if (carteira.Saldo <= 0)
        {
            return;
        }

        foreach (var divida in await carteiras.ListarDividasAbertasAsync(carteira.Id, cancellationToken))
        {
            var valor = Math.Min(carteira.Saldo, divida.ValorRestante);
            if (valor <= 0)
            {
                break;
            }

            var pagamento = divida.Pagar(valor, agora);
            if (!carteira.Debitar(valor, agora).Sucesso)
            {
                throw new InvalidOperationException("O pagamento da dívida passou do saldo.");
            }

            carteiras.Adicionar(pagamento);
            carteiras.Adicionar(Lancamento.DeQuitacao(pagamento, carteira.Id));
            metricas.DividaPaga(divida.Quitada);
        }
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

        if (movimentacao.Tipo == TipoLancamento.QuitacaoDivida)
        {
            throw new ArgumentException("A quitação de dívida é criada só por Contas.", nameof(movimentacao));
        }

        if (movimentacao.Descricao?.Length > Movimentacao.TamanhoMaximoDescricao)
        {
            throw new ArgumentException(
                $"A descrição tem no máximo {Movimentacao.TamanhoMaximoDescricao} caracteres.", nameof(movimentacao));
        }
    }
}
