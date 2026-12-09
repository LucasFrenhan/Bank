using Bank.Modulos.Cartoes.Domain;

namespace Bank.Modulos.Cartoes.Application.Abstracoes;

internal sealed record ItemFatura(string Estabelecimento, string Descricao, decimal Valor, DateOnly DataCompra);

/// <summary>Leitura de faturas (specs/014-cartao-credito-cobrancas, US4).</summary>
internal interface IFaturaConsultas
{
    Task<IReadOnlyList<Fatura>> ListarAsync(CartaoId cartaoId, CancellationToken cancellationToken);

    Task<Fatura?> ObterAsync(CartaoId cartaoId, CompetenciaFatura competencia, short sequencia, CancellationToken cancellationToken);

    /// <summary>Lançamentos por data da compra, do mais novo para o mais antigo.</summary>
    Task<IReadOnlyList<ItemFatura>> ListarLancamentosAsync(FaturaId faturaId, CancellationToken cancellationToken);
}
