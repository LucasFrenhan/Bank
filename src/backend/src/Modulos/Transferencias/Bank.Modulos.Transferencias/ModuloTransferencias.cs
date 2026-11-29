using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.Modulos.Transferencias;

/// <summary>
/// Ponto de registro do módulo Transferências (specs/017-modulos-fundacao, contracts/formato-modulo.md 1.1.0;
/// specs/020-modulo-transferencias, research R9). Único tipo público fora do contrato.
/// </summary>
public static class ModuloTransferencias
{
    /// <summary>Nome do medidor das métricas de transferência, para a exportação da API (research R8).</summary>
    public const string NomeMedidor = "Bank.Transferencias";

    /// <summary>Registro comum à API e ao Worker.</summary>
    public static IServiceCollection AddModuloTransferencias(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Só na API.</summary>
    public static IServiceCollection AddModuloTransferenciasApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Só no Worker: nada próprio (formato 1.1.0).</summary>
    public static IServiceCollection AddModuloTransferenciasWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Rotas de <c>/api/v1/transferencias</c>.</summary>
    public static IEndpointRouteBuilder MapModuloTransferencias(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        return rotas;
    }
}
