using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Domain;

namespace Bank.Modulos.Cartoes.Application.Estornos;

/// <summary>
/// Apuração dos créditos de estorno quando a fatura fecha, com o cartão bloqueado (specs/027-pagamento-parcial-estorno,
/// FR-016 a FR-018a; research R3, R4): a sobra vai para a fatura não paga da competência seguinte e o crédito usado,
/// menos a parte que quitou juros, libera limite com o id da fatura.
/// </summary>
internal sealed class ApuracaoNoFechamento(IFaturaRepositorio faturas, LiberacaoDeLimite liberacao)
{
    public async Task<ResultadoApuracao> ApurarAsync(Cartao cartao, Fatura fatura, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        ArgumentNullException.ThrowIfNull(fatura);
        if (fatura.Creditos == 0)
        {
            return ResultadoApuracao.Vazia;
        }

        var creditos = await faturas.ListarCreditosAsync(fatura.Id, cancellationToken);
        var seguinte = ApuracaoCreditos.Sobra(fatura) > 0
            ? await faturas.ObterOuAbrirNaoPagaAsync(cartao.Id, CompetenciaFatura.DoMes(fatura.Competencia).Somar(1), agora, cancellationToken)
            : null;
        var apuracao = ApuracaoCreditos.Apurar(fatura, creditos, seguinte, agora);
        foreach (var lancamento in apuracao.Lancamentos)
        {
            faturas.Adicionar(lancamento);
        }

        await liberacao.LiberarAsync(cartao, fatura.Id.Valor, apuracao.ValorLiberado, agora, cancellationToken);
        return apuracao;
    }
}
