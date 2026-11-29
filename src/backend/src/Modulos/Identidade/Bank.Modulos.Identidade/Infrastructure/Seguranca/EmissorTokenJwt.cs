using Bank.Modulos.Identidade.Application.Abstracoes;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Sessoes;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Bank.Modulos.Identidade.Infrastructure.Seguranca;

/// <summary>
/// Emite o JWT HS256 com as claims do contrato (FR-017, FR-018; research R4) e a sessão (spec 016). A carteira vem da
/// porta do contrato (specs/018-modulo-identidade, research R5); nomes e valores das claims não mudam.
/// </summary>
internal sealed class EmissorTokenJwt(IOptions<JwtOptions> opcoes, TimeProvider relogio) : IEmissorToken
{
    private readonly JsonWebTokenHandler _handler = new();

    public TokenEmitido Emitir(Usuario usuario, Guid carteiraId, SessaoId sessaoId)
    {
        ArgumentNullException.ThrowIfNull(usuario);

        var configuracao = opcoes.Value;
        var agora = relogio.GetUtcNow().UtcDateTime;

        var descritor = new SecurityTokenDescriptor
        {
            Issuer = configuracao.Emissor,
            Audience = configuracao.Audiencia,
            IssuedAt = agora,
            NotBefore = agora,
            Expires = agora.AddSeconds(configuracao.ExpiracaoSegundos),
            SigningCredentials = new SigningCredentials(configuracao.CriarChave(), JwtOptions.Algoritmo),
            Claims = new Dictionary<string, object>
            {
                [ClaimsIdentidade.Sub] = usuario.Id.ToString(),
                [ClaimsIdentidade.Email] = usuario.Email,
                [ClaimsIdentidade.TipoConta] = usuario.TipoConta.ToString(),
                [ClaimsIdentidade.CarteiraId] = carteiraId.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
                [ClaimsIdentidade.Sessao] = sessaoId.ToString(),
            },
        };

        return new TokenEmitido(_handler.CreateToken(descritor), configuracao.ExpiracaoSegundos);
    }
}
