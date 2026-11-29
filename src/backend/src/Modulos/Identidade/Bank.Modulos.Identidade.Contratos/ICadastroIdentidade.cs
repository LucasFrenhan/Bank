using Bank.SharedKernel;

namespace Bank.Modulos.Identidade.Contratos;

/// <summary>Dados de cadastro de Identidade; todos opcionais para que ausências virem erros por campo.</summary>
public sealed record NovoUsuario(string? NomeCompleto, string? Email, string? Documento, string? TipoConta, string? Senha);

/// <summary>Usuário validado e incluído na unidade de trabalho do escopo, ainda não gravado.</summary>
public sealed record UsuarioPreparado(
    UsuarioId UsuarioId,
    string NomeCompleto,
    string Email,
    string Documento,
    TipoConta TipoConta,
    DateTimeOffset CriadoEm);

/// <summary>
/// Cadastro em duas fases, orquestrado pelo núcleo antigo na mesma transação da carteira (specs/018-modulo-identidade,
/// research R6; contracts/contrato-publico-identidade.md, "Cadastro").
/// </summary>
public interface ICadastroIdentidade
{
    /// <summary>
    /// Valida todos os campos (erros acumulados), verifica e-mail e depois documento, gera o hash da senha e inclui o
    /// usuário na unidade de trabalho do escopo, sem gravar.
    /// </summary>
    Task<Resultado<UsuarioPreparado>> PrepararAsync(NovoUsuario novo, CancellationToken cancellationToken);

    /// <summary>Erro de Identidade para a restrição violada na confirmação, ou <c>null</c> se ela não for de Identidade.</summary>
    Erro? ErroDeDuplicidade(string restricao);

    /// <summary>Depois da confirmação: métrica e log do cadastro.</summary>
    void RegistrarConcluido(UsuarioPreparado usuario);
}

/// <summary>
/// Porta implementada fora do módulo (núcleo antigo): identificador da carteira do titular para a claim
/// <c>carteira_id</c> (specs/018-modulo-identidade, research R5).
/// </summary>
public interface ICarteiraDoTitular
{
    /// <summary><c>null</c> se o usuário não tiver carteira.</summary>
    Task<Guid?> ObterCarteiraIdAsync(UsuarioId usuarioId, CancellationToken cancellationToken);
}
