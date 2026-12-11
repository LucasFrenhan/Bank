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

    /// <summary>Liberação já recebida (specs/027-pagamento-parcial-estorno, research R4).</summary>
    Task<LiberacaoLimite?> ObterLiberacaoAsync(CartaoBandeiraId cartaoId, LiberacaoEmissorId liberacaoId, CancellationToken cancellationToken);

    void Adicionar(LiberacaoLimite liberacao);
}

/// <summary>Um aviso de estorno com o estorno que ele avisa.</summary>
internal sealed record AvisoEstornoLido(AvisoEstorno Aviso, EstornoBandeira Estorno);

/// <summary>
/// Estornos e avisos (specs/027-pagamento-parcial-estorno, data-model §4). Quem altera um estorno bloqueia antes o cartão
/// da autorização, como nas demais mudanças da bandeira.
/// </summary>
internal interface IEstornoRepositorio
{
    /// <summary>Leitura sem rastreamento.</summary>
    Task<EstornoBandeira?> ObterAsync(EstornoBandeiraId id, CancellationToken cancellationToken);

    /// <summary>Leitura para alterar; chame depois de bloquear o cartão.</summary>
    Task<EstornoBandeira?> ObterParaAlterarAsync(EstornoBandeiraId id, CancellationToken cancellationToken);

    Task<EstornoBandeira?> ObterPorChaveAsync(string emissor, Guid chave, CancellationToken cancellationToken);

    /// <summary>O pendente ou aprovado da autorização, para alterar; chame depois de bloquear o cartão.</summary>
    Task<EstornoBandeira?> ObterAtivoAsync(AutorizacaoBandeiraId autorizacaoId, CancellationToken cancellationToken);

    /// <summary>Do mais antigo para o mais novo; sem situação, todos.</summary>
    Task<IReadOnlyList<EstornoBandeira>> ListarAsync(SituacaoEstornoBandeira? situacao, int limite, CancellationToken cancellationToken);

    /// <summary>Pendentes criados antes de <paramref name="criadoAntesDe"/>, os mais antigos primeiro.</summary>
    Task<IReadOnlyList<EstornoBandeiraId>> ListarPendentesAsync(DateTimeOffset criadoAntesDe, int lote, CancellationToken cancellationToken);

    /// <summary>Avisos ainda não recebidos pelo emissor, do mais antigo para o mais novo.</summary>
    Task<IReadOnlyList<AvisoEstornoLido>> ListarAvisosAsync(string emissor, int limite, CancellationToken cancellationToken);

    /// <summary>Aviso do emissor, para alterar.</summary>
    Task<AvisoEstorno?> ObterAvisoAsync(AvisoEstornoId id, string emissor, CancellationToken cancellationToken);

    void Adicionar(EstornoBandeira estorno);

    void Adicionar(AvisoEstorno aviso);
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
