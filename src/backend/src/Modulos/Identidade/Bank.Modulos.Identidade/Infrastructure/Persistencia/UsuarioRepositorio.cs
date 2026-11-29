using Bank.Modulos.Identidade.Application.Abstracoes;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Identidade.Infrastructure.Persistencia;

/// <summary>
/// Persistência de usuários (specs/003-usuarios-carteiras, research R7). O usuário novo é gravado pela unidade de
/// trabalho junto com a carteira (specs/018-modulo-identidade, research R6).
/// </summary>
internal sealed class UsuarioRepositorio(IdentidadeDbContext contexto) : IUsuarioRepositorio
{
    public Task<bool> ExisteEmailAsync(string email, CancellationToken cancellationToken) =>
        contexto.Usuarios.AnyAsync(u => u.Email == email, cancellationToken);

    public Task<bool> ExisteDocumentoAsync(string documento, CancellationToken cancellationToken) =>
        contexto.Usuarios.AnyAsync(u => u.Documento == documento, cancellationToken);

    public Task<Usuario?> ObterPorEmailAsync(string email, CancellationToken cancellationToken) =>
        contexto.Usuarios.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);

    public Task<Usuario?> ObterPorIdAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        contexto.Usuarios.SingleOrDefaultAsync(u => u.Id == usuarioId, cancellationToken);

    public void Adicionar(Usuario usuario) => contexto.Usuarios.Add(usuario);

    public Task AtualizarAsync(Usuario usuario, CancellationToken cancellationToken) =>
        contexto.SaveChangesAsync(cancellationToken);
}
