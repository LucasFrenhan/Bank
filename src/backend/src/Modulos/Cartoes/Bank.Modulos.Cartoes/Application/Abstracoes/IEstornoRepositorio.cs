using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;

namespace Bank.Modulos.Cartoes.Application.Abstracoes;

/// <summary>A compra de uma cobrança com o id da autorização dela na bandeira (nulo nas decididas pelo banco).</summary>
internal sealed record CompraEstornavel(CompraCartao Compra, AutorizacaoBandeiraId? AutorizacaoBandeiraId);

/// <summary>A cobrança e o cartão de um estorno, para bloquear na ordem antes de lê-lo.</summary>
internal sealed record ReferenciaEstorno(ReferenciaCobranca Cobranca, CartaoId CartaoId);

/// <summary>
/// Estornos e avisos de estorno (specs/027-pagamento-parcial-estorno, research R5 a R7; data-model §1). As escritas são
/// feitas com o cartão da compra bloqueado, que serializa o estorno com as faturas.
/// </summary>
internal interface IEstornoRepositorio
{
    /// <summary>A compra da cobrança, sem rastreamento.</summary>
    Task<CompraEstornavel?> ObterCompraDaCobrancaAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken);

    /// <summary>A compra da autorização na bandeira, sem rastreamento.</summary>
    Task<CompraEstornavel?> ObterCompraDaAutorizacaoAsync(AutorizacaoBandeiraId autorizacao, CancellationToken cancellationToken);

    /// <summary>A cobrança e o cartão do estorno, sem rastreamento.</summary>
    Task<ReferenciaEstorno?> ObterReferenciaAsync(EstornoId estornoId, CancellationToken cancellationToken);

    /// <summary>O estorno, rastreado.</summary>
    Task<Estorno?> ObterAsync(EstornoId estornoId, CancellationToken cancellationToken);

    /// <summary>O estorno aguardando ou aprovado da compra, rastreado (FR-014).</summary>
    Task<Estorno?> ObterAtivoAsync(CompraCartaoId compraId, CancellationToken cancellationToken);

    /// <summary>O expirado mais recente da compra, rastreado (aprovação tardia; R7).</summary>
    Task<Estorno?> ObterUltimoExpiradoAsync(CompraCartaoId compraId, CancellationToken cancellationToken);

    /// <summary>Algum estorno já tem este id da bandeira (o índice único não admite outro).</summary>
    Task<bool> IdDaBandeiraEmUsoAsync(EstornoBandeiraId estornoBandeiraId, CancellationToken cancellationToken);

    /// <summary>O estorno da compra com a chave do cobrador, rastreado.</summary>
    Task<Estorno?> ObterPorChaveAsync(CompraCartaoId compraId, Guid chaveIdempotencia, CancellationToken cancellationToken);

    /// <summary>O mais recente de cada cobrança, sem rastreamento.</summary>
    Task<IReadOnlyList<Estorno>> ListarMaisRecentesAsync(IReadOnlyCollection<ReferenciaCobranca> cobrancas, CancellationToken cancellationToken);

    /// <summary>O mais recente de cada compra, sem rastreamento (consulta de fatura).</summary>
    Task<IReadOnlyList<Estorno>> ListarMaisRecentesDasComprasAsync(IReadOnlyCollection<CompraCartaoId> compras, CancellationToken cancellationToken);

    /// <summary>Aguardando com envio à bandeira antes de <paramref name="enviadosAntesDe"/>, os mais antigos primeiro (R7).</summary>
    Task<IReadOnlyList<EstornoId>> ListarAExpirarAsync(DateTimeOffset enviadosAntesDe, int lote, CancellationToken cancellationToken);

    /// <summary>O aviso da bandeira já foi processado.</summary>
    Task<bool> AvisoProcessadoAsync(AvisoEstornoBandeiraId avisoId, CancellationToken cancellationToken);

    void Adicionar(Estorno estorno);

    void Adicionar(AvisoEstorno aviso);
}
