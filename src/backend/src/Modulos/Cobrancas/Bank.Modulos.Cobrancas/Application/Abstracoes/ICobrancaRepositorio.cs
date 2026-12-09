using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;

namespace Bank.Modulos.Cobrancas.Application.Abstracoes;

/// <summary>Pagamento já aprovado com uma chave de idempotência (specs/014-cartao-credito-cobrancas, FR-019).</summary>
internal sealed record PagamentoAprovado(
    CobrancaId CobrancaId,
    decimal Valor,
    string CodigoBandeira,
    string UltimosDigitos,
    string CodigoAutorizacao,
    string LojistaNome,
    DateTimeOffset PagaEm,
    int Parcelas,
    decimal Total);

/// <summary>Persistência de cobranças e do pagamento (specs/014-cartao-credito-cobrancas, US2 e US3).</summary>
internal interface ICobrancaRepositorio
{
    void Adicionar(Cobranca cobranca);

    /// <summary>Bloqueia a cobrança; exige transação.</summary>
    Task<Cobranca?> BloquearAsync(CobrancaId cobrancaId, CancellationToken cancellationToken);

    /// <summary>Registra o recebível e o evento (outbox) de uma aprovação; autorização e compra são de Cartões.</summary>
    void Adicionar(ExecucaoPagamento execucao);
}
