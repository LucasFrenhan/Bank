using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Cobrancas.Application.Abstracoes;

/// <summary>Cobrança com o lojista; a Application decide o que cada pessoa pode ver (FR-011).</summary>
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
    DateTimeOffset? UltimaRecusaEm);

/// <summary>Página de uma consulta, com o total que respeita os filtros.</summary>
internal sealed record Pagina<T>(IReadOnlyList<T> Itens, int TotalItens);

/// <summary>Leitura de cobranças (specs/014-cartao-credito-cobrancas, US2).</summary>
internal interface ICobrancaConsultas
{
    Task<DadosCobranca?> ObterAsync(CobrancaId cobrancaId, CancellationToken cancellationToken);

    Task<DadosCobranca?> ObterPorCodigoAsync(CodigoCobranca codigo, CancellationToken cancellationToken);

    /// <summary>Emitidas pelo lojista, das mais novas para as mais antigas.</summary>
    Task<Pagina<DadosCobranca>> ListarDoLojistaAsync(UsuarioId lojista, StatusCobranca? status, int deslocamento, int quantidade, CancellationToken cancellationToken);
}
