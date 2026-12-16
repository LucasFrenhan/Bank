using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Cobrancas.Application.Abstracoes;

/// <summary>
/// Destinatária da cobrança direcionada, com o documento já mascarado (specs/028-notificacoes-clientes, FR-029; R6).
/// </summary>
internal sealed record DestinatarioCobranca(UsuarioId UsuarioId, string Nome, string DocumentoMascarado);

/// <summary>
/// Cobrança com o lojista; a Application decide o que cada pessoa pode ver (FR-011). Na direcionada,
/// <see cref="DestinatarioUsuarioId"/> decide o acesso e <see cref="Destinatario"/> traz o que aparece na resposta
/// (specs/028-notificacoes-clientes, R6). <see cref="Status"/> é o efetivo no dia de Brasília: a pendente com o prazo
/// encerrado já vem como expirada (specs/030-cobrancas-recebidas, R2).
/// </summary>
internal sealed record DadosCobranca(
    CobrancaId CobrancaId,
    CodigoCobranca Codigo,
    UsuarioId LojistaUsuarioId,
    string LojistaNome,
    string LojistaDocumento,
    decimal Valor,
    string Descricao,
    StatusCobranca Status,
    DateTimeOffset CriadoEm,
    DateTimeOffset? PagaEm,
    DateTimeOffset? CanceladaEm,
    UsuarioId? PagadorUsuarioId,
    string? CodigoBandeira,
    string? UltimosDigitosCartao,
    string? CodigoAutorizacao,
    MotivoRecusa? UltimaRecusaMotivo,
    DateTimeOffset? UltimaRecusaEm,
    UsuarioId? DestinatarioUsuarioId = null,
    DestinatarioCobranca? Destinatario = null,
    DateOnly? ValidaAte = null,
    DateTimeOffset? RecusadaEm = null)
{
    /// <summary>Mesma regra de <see cref="Cobranca.PodeSerVistaPor"/> (R6).</summary>
    public bool PodeSerVistaPor(UsuarioId usuario) => Cobranca.PodeSerVista(LojistaUsuarioId, DestinatarioUsuarioId, usuario);
}

/// <summary>
/// O que o cobrador recebeu pela cobrança e o que cada estorno debitou (specs/027-pagamento-parcial-estorno, R8): base
/// de <c>valorADebitar</c> e <c>valorDebitado</c>.
/// </summary>
internal sealed record DadosEstornoCobrador(decimal ValorRecebido, IReadOnlyDictionary<Guid, decimal> Debitados);

/// <summary>Página de uma consulta, com o total que respeita os filtros.</summary>
internal sealed record Pagina<T>(IReadOnlyList<T> Itens, int TotalItens);

/// <summary>Leitura de cobranças (specs/014-cartao-credito-cobrancas, US2).</summary>
internal interface ICobrancaConsultas
{
    Task<DadosCobranca?> ObterAsync(CobrancaId cobrancaId, CancellationToken cancellationToken);

    Task<DadosCobranca?> ObterPorCodigoAsync(CodigoCobranca codigo, CancellationToken cancellationToken);

    /// <summary>Emitidas pelo lojista, das mais novas para as mais antigas; <paramref name="status"/> é o efetivo.</summary>
    Task<Pagina<DadosCobranca>> ListarDoLojistaAsync(UsuarioId lojista, StatusCobranca? status, int deslocamento, int quantidade, CancellationToken cancellationToken);

    /// <summary>Direcionadas a esta PF, das mais novas para as mais antigas (specs/030-cobrancas-recebidas, FR-012).</summary>
    Task<Pagina<DadosCobranca>> ListarDaDestinatariaAsync(UsuarioId destinataria, StatusCobranca? status, int deslocamento, int quantidade, CancellationToken cancellationToken);

    /// <summary>Das cobranças que têm recebível (pagas com cartão).</summary>
    Task<IReadOnlyDictionary<CobrancaId, DadosEstornoCobrador>> ObterDadosEstornoAsync(IReadOnlyCollection<CobrancaId> cobrancas, CancellationToken cancellationToken);
}
