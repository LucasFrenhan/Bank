using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bank.Modulos.Identidade.Endpoints.Seguranca;

/// <summary>Exige uma <see cref="Permissao"/> do perfil indicado pela claim <c>tipo_conta</c>.</summary>
internal sealed class PermissaoRequirement(Permissao permissao) : IAuthorizationRequirement
{
    public Permissao Permissao { get; } = permissao;
}

/// <summary>Consulta a matriz do contrato (<see cref="PermissoesPorPerfil"/>) — research R5 da spec 003.</summary>
internal sealed class PermissaoRequirementHandler : AuthorizationHandler<PermissaoRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissaoRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);

        var tipoConta = TiposConta.Converter(context.User.FindFirst(ClaimsIdentidade.TipoConta)?.Value);

        if (tipoConta.Sucesso && PermissoesPorPerfil.Possui(tipoConta.Valor, requirement.Permissao))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Políticas de Identidade usadas pelos endpoints dos hosts e do módulo (specs/003-usuarios-carteiras, FR-020 e FR-023;
/// specs/018-modulo-identidade, research R8): <see cref="PoliticasIdentidade.UsuarioAutenticado"/> e uma
/// <c>Permissao:&lt;nome&gt;</c> por permissão.
/// </summary>
internal static class PoliticasAutorizacao
{
    public static void Adicionar(IServiceCollection servicos)
    {
        servicos.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, PermissaoRequirementHandler>());

        var autorizacao = servicos.AddAuthorizationBuilder()
            .AddPolicy(PoliticasIdentidade.UsuarioAutenticado, politica => politica
                .RequireAuthenticatedUser()
                .RequireClaim(ClaimsIdentidade.Sub)
                .RequireClaim(ClaimsIdentidade.TipoConta)
                .RequireClaim(ClaimsIdentidade.CarteiraId));

        foreach (var permissao in Enum.GetValues<Permissao>())
        {
            autorizacao.AddPolicy(PoliticasIdentidade.Permissao(permissao), politica => politica
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissaoRequirement(permissao)));
        }
    }
}
