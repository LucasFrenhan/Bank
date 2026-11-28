using System.Security.Claims;

namespace Bank.Modulos.Identidade.Contratos;

/// <summary>
/// Nomes das políticas de autorização registradas por Identidade e usadas nos endpoints dos hosts
/// (specs/003-usuarios-carteiras, FR-020 e FR-023; specs/018-modulo-identidade, research R4).
/// </summary>
public static class PoliticasIdentidade
{
    /// <summary>Token válido com as claims de identidade exigidas (<c>sub</c>, <c>tipo_conta</c>, <c>carteira_id</c>).</summary>
    public const string UsuarioAutenticado = "UsuarioAutenticado";

    public const string PrefixoPermissao = "Permissao:";

    /// <summary>Política que exige a <paramref name="permissao"/> do perfil do token.</summary>
    public static string Permissao(Permissao permissao) => PrefixoPermissao + permissao;
}

/// <summary>Nomes das claims do token de acesso (specs/003-usuarios-carteiras, contracts/usuarios-carteiras-api.md).</summary>
public static class ClaimsIdentidade
{
    public const string Sub = "sub";
    public const string Email = "email";
    public const string TipoConta = "tipo_conta";
    public const string CarteiraId = "carteira_id";

    /// <summary>Sessão de origem do token (specs/016-sessao-refresh-token, research R5).</summary>
    public const string Sessao = "sid";
}

/// <summary>Leitura do titular a partir do token (specs/005-usuarios-me, research R2).</summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>Lê a claim <c>sub</c>; falso se ausente ou se não for um identificador válido.</summary>
    public static bool TentarObterUsuarioId(this ClaimsPrincipal usuario, out UsuarioId usuarioId)
    {
        ArgumentNullException.ThrowIfNull(usuario);

        var valido = Guid.TryParse(usuario.FindFirst(ClaimsIdentidade.Sub)?.Value, out var valor);
        usuarioId = UsuarioId.De(valor);
        return valido;
    }
}
