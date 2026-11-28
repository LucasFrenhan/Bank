using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;

namespace Bank.Modulos.Identidade.Application.Abstracoes;

/// <summary>
/// Persistência do agregado <see cref="Usuario"/> (implementada em Infrastructure). A gravação de um usuário novo é
/// feita pela unidade de trabalho do escopo (specs/018-modulo-identidade, research R6).
/// </summary>
internal interface IUsuarioRepositorio
{
    Task<bool> ExisteEmailAsync(string email, CancellationToken cancellationToken);

    Task<bool> ExisteDocumentoAsync(string documento, CancellationToken cancellationToken);

    Task<Usuario?> ObterPorEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>Usuário para emitir o token na renovação (specs/016-sessao-refresh-token).</summary>
    Task<Usuario?> ObterPorIdAsync(UsuarioId usuarioId, CancellationToken cancellationToken);

    /// <summary>Inclui o usuário novo na unidade de trabalho, sem gravar.</summary>
    void Adicionar(Usuario usuario);

    /// <summary>Grava alterações de um usuário obtido por este repositório (ex.: rehash da senha).</summary>
    Task AtualizarAsync(Usuario usuario, CancellationToken cancellationToken);
}
