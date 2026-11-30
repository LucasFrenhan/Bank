using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Identidade.Application.Usuarios;

/// <summary>Dados de cadastro de Identidade; todos opcionais para que ausências virem erros por campo.</summary>
internal sealed record NovoUsuario(string? NomeCompleto, string? Email, string? Documento, string? TipoConta, string? Senha);

/// <summary>Usuário validado e incluído na unidade de trabalho do escopo, ainda não gravado.</summary>
internal sealed record UsuarioPreparado(
    UsuarioId UsuarioId,
    string NomeCompleto,
    string Email,
    string Documento,
    TipoConta TipoConta,
    DateTimeOffset CriadoEm);

/// <summary>
/// Cadastro em duas fases, orquestrado por <see cref="RegistrarUsuario"/> na mesma transação da conta
/// (specs/018-modulo-identidade, research R6). Interno desde a spec 024 (research R2): o único consumidor é o próprio
/// módulo.
/// </summary>
internal interface ICadastroIdentidade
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
