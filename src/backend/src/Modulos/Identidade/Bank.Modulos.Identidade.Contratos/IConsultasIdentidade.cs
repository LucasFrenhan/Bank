using Bank.SharedKernel;

namespace Bank.Modulos.Identidade.Contratos;

/// <summary>Dados cadastrais do titular (specs/005-usuarios-me, data-model). Sem senha.</summary>
public sealed record TitularIdentidade(
    UsuarioId UsuarioId,
    string NomeCompleto,
    string Email,
    string Documento,
    TipoConta TipoConta,
    DateTimeOffset CriadoEm)
{
    /// <summary>Tamanho máximo do nome completo ou razão social, para quem guarda nomes vindos de Identidade (cartão, compras).</summary>
    public const int TamanhoMaximoNome = 150;
}

/// <summary>Usuário encontrado pelo documento (specs/006-transferencias, FR-002). A carteira é consultada em Contas.</summary>
public sealed record UsuarioEncontrado(UsuarioId UsuarioId, string Nome, string Documento, TipoConta TipoConta);

/// <summary>Consultas de Identidade para os outros contextos (specs/018-modulo-identidade, research R4 e R7).</summary>
public interface IConsultasIdentidade
{
    Task<TitularIdentidade?> ObterTitularAsync(UsuarioId usuarioId, CancellationToken cancellationToken);

    /// <summary>
    /// Titulares de vários usuários numa leitura (extrato, comprovante, cobranças, carteira), no lugar dos joins com
    /// <c>usuarios</c> que o núcleo antigo fazia (specs/018-modulo-identidade, research R7). Ids inexistentes ficam de fora.
    /// </summary>
    Task<IReadOnlyDictionary<UsuarioId, TitularIdentidade>> ObterTitularesAsync(IReadOnlyCollection<UsuarioId> usuarios, CancellationToken cancellationToken);

    /// <param name="documento">Documento já normalizado (ver <see cref="NormalizarDocumento"/>).</param>
    Task<UsuarioEncontrado?> ObterPorDocumentoAsync(string documento, CancellationToken cancellationToken);

    /// <summary>CPF ou CNPJ normalizado (sem máscara, maiúsculas), ou os erros de validação no <paramref name="campo"/>.</summary>
    Resultado<string> NormalizarDocumento(string? documento, string campo);

    /// <summary>Documento mascarado para exibição (comprovantes e extrato).</summary>
    string OcultarDocumento(string documento);
}
