using Bandeira.Api.Domain;

namespace Bandeira.Api.Application.Abstracoes;

/// <summary>Cartões da bandeira. Toda mudança de limite passa por <see cref="BloquearAsync"/> (Princípio IV).</summary>
internal interface ICartaoBandeiraRepositorio
{
    /// <summary>Leitura sem bloqueio, só se o cartão for do emissor.</summary>
    Task<CartaoBandeira?> ObterAsync(CartaoBandeiraId id, string emissor, CancellationToken cancellationToken);

    Task<CartaoBandeira?> ObterPorChaveRegistroAsync(string emissor, Guid chave, CancellationToken cancellationToken);

    Task<bool> ExisteImpressaoAsync(string impressaoNumero, CancellationToken cancellationToken);

    /// <summary>Id do cartão do emissor com essa impressão do número, ou nulo.</summary>
    Task<CartaoBandeiraId?> ObterIdPorImpressaoAsync(string impressaoNumero, string emissor, CancellationToken cancellationToken);

    /// <summary>Bloqueia o cartão (<c>SELECT ... FOR UPDATE</c>) e o carrega com as faturas em atraso. Exige transação.</summary>
    Task<CartaoBandeira?> BloquearAsync(CartaoBandeiraId id, CancellationToken cancellationToken);

    void Adicionar(CartaoBandeira cartao);
}

internal interface IAutorizacaoBandeiraRepositorio
{
    Task<AutorizacaoBandeira?> ObterPorChaveAsync(string emissor, Guid chave, CancellationToken cancellationToken);

    /// <summary>Leitura sem rastreamento; com emissor, só se a autorização for dele.</summary>
    Task<AutorizacaoBandeira?> ObterAsync(AutorizacaoBandeiraId id, string? emissor, CancellationToken cancellationToken);

    /// <summary>Leitura para alterar; chame depois de bloquear o cartão.</summary>
    Task<AutorizacaoBandeira?> ObterParaAlterarAsync(AutorizacaoBandeiraId id, CancellationToken cancellationToken);

    /// <summary>Reservas com <c>reservada_ate &lt; agora</c>, as mais antigas primeiro.</summary>
    Task<IReadOnlyList<AutorizacaoBandeiraId>> ListarReservasVencidasAsync(DateTimeOffset agora, int lote, CancellationToken cancellationToken);

    void Adicionar(AutorizacaoBandeira autorizacao);
}

internal interface IAvisosRepositorio
{
    Task<PagamentoFatura?> ObterPagamentoAsync(CartaoBandeiraId cartaoId, FaturaEmissorId faturaId, CancellationToken cancellationToken);

    void Adicionar(PagamentoFatura pagamento);
}

/// <summary>Transação explícita: tudo o que a operação alterar é gravado no commit.</summary>
internal interface IUnidadeDeTrabalho
{
    /// <summary>
    /// Abre a transação, executa, grava e confirma. Uma violação de unicidade vira
    /// <see cref="ViolacaoUnicidadeException"/>, e o estado rastreado é descartado.
    /// </summary>
    Task<T> EmTransacaoAsync<T>(Func<CancellationToken, Task<T>> operacao, CancellationToken cancellationToken);
}

/// <summary>Outra requisição gravou a mesma chave no meio do caminho; quem chama repete a operação.</summary>
internal sealed class ViolacaoUnicidadeException : Exception
{
    public ViolacaoUnicidadeException()
    {
    }

    public ViolacaoUnicidadeException(string message)
        : base(message)
    {
    }

    public ViolacaoUnicidadeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Impressão do número (HMAC com a chave da bandeira): o número nunca é gravado (R3).</summary>
internal interface IImpressaoNumero
{
    string Calcular(string numero);
}
