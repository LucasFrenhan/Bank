using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.Modulos.Contas;

/// <summary>
/// Ponto de registro do módulo Contas (specs/017-modulos-fundacao, contracts/formato-modulo.md 1.1.0;
/// specs/019-modulo-contas, research R12). Único tipo público fora do contrato.
/// </summary>
public static class ModuloContas
{
    /// <summary>Registro comum à API e ao Worker: persistência, consultas, movimentação e abertura de conta.</summary>
    public static IServiceCollection AddModuloContas(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Só na API: carteira do titular, porta de Identidade, migrations e aberturas pendentes.</summary>
    public static IServiceCollection AddModuloContasApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Só no Worker: nada próprio por enquanto (formato 1.1.0).</summary>
    public static IServiceCollection AddModuloContasWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Endpoint da carteira do titular.</summary>
    public static IEndpointRouteBuilder MapModuloContas(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        return rotas;
    }
}
