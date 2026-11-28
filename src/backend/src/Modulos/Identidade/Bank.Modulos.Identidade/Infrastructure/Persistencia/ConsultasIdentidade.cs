using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Identidade.Infrastructure.Persistencia;

/// <summary>
/// Consultas do contrato de Identidade (specs/018-modulo-identidade, research R4 e R7): leituras sem rastreamento, só
/// de <c>usuarios</c>, e as regras de documento que outros contextos precisam (normalizar e ocultar). Sem logs: e-mail
/// e documento não podem ir para a telemetria (specs/005-usuarios-me, FR-006).
/// </summary>
internal sealed class ConsultasIdentidade(IdentidadeDbContext contexto) : IConsultasIdentidade
{
    public Task<TitularIdentidade?> ObterTitularAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        contexto.Usuarios
            .AsNoTracking()
            .Where(u => u.Id == usuarioId)
            .Select(u => new TitularIdentidade(u.Id, u.NomeCompleto, u.Email, u.Documento, u.TipoConta, u.CriadoEm))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<UsuarioId, TitularIdentidade>> ObterTitularesAsync(
        IReadOnlyCollection<UsuarioId> usuarios, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(usuarios);
        if (usuarios.Count == 0)
        {
            return new Dictionary<UsuarioId, TitularIdentidade>();
        }

        var ids = usuarios.Distinct().ToList();
        return await contexto.Usuarios
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new TitularIdentidade(u.Id, u.NomeCompleto, u.Email, u.Documento, u.TipoConta, u.CriadoEm))
            .ToDictionaryAsync(t => t.UsuarioId, cancellationToken);
    }

    /// <summary>Usuário pelo documento normalizado (índice único ux_usuarios_documento).</summary>
    public Task<UsuarioEncontrado?> ObterPorDocumentoAsync(string documento, CancellationToken cancellationToken) =>
        contexto.Usuarios
            .AsNoTracking()
            .Where(u => u.Documento == documento)
            .Select(u => new UsuarioEncontrado(u.Id, u.NomeCompleto, u.Documento, u.TipoConta))
            .SingleOrDefaultAsync(cancellationToken);

    public Resultado<string> NormalizarDocumento(string? documento, string campo)
    {
        var normalizado = Documento.CriarSemTipo(documento, campo);
        return normalizado.Sucesso ? Resultado.Ok(normalizado.Valor.Valor) : Resultado.Falha<string>(normalizado.Erros);
    }

    public string OcultarDocumento(string documento) => Documento.Ocultar(documento);
}
