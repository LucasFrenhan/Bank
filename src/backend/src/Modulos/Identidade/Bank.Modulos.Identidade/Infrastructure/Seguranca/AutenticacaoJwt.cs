using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Identidade.Infrastructure.Seguranca;

/// <summary>
/// Validação do JWT Bearer emitido por Identidade (specs/003-usuarios-carteiras, FR-020; research R4). Fica na
/// Infrastructure porque usa <see cref="JwtOptions"/> (specs/018-modulo-identidade, research R8). Desafios 401/403 saem
/// sem corpo e são convertidos em <c>ProblemDetails</c> pelo pipeline de erros do host (specs/002-setup-api, R6).
/// </summary>
internal static class AutenticacaoJwt
{
    public static void Adicionar(IServiceCollection servicos)
    {
        servicos.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        servicos.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                bearer.MapInboundClaims = false; // mantém sub, tipo_conta e carteira_id como emitidos
                bearer.TokenValidationParameters = jwt.Value.CriarParametrosValidacao();
            });
    }
}
