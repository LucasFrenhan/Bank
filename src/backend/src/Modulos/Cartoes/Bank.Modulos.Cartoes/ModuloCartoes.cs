using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.Modulos.Cartoes;

/// <summary>
/// Ponto de registro do módulo Cartões (specs/017-modulos-fundacao, contracts/formato-modulo.md 1.1.0;
/// specs/021-modulo-cartoes, research R13). Único tipo público fora do contrato.
/// </summary>
public static class ModuloCartoes
{
    /// <summary>Medidor das métricas de cartões, autorizações e faturas, para a exportação da API (research R11).</summary>
    public const string NomeMedidor = "Bank.Cartoes";

    /// <summary>Medidor das métricas da rotina diária, para a exportação do Worker (research R11).</summary>
    public const string NomeMedidorProcessamento = "Bank.Processamento";

    /// <summary>Fonte dos spans da rotina diária, para a exportação do Worker (research R9).</summary>
    public const string NomeFonteProcessamento = "Bank.Processamento";

    /// <summary>Registro comum à API e ao Worker.</summary>
    public static IServiceCollection AddModuloCartoes(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Só na API.</summary>
    public static IServiceCollection AddModuloCartoesApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Só no Worker.</summary>
    public static IServiceCollection AddModuloCartoesWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>As rotas de <c>/api/v1/cartoes</c> e <c>/api/v1/faturas</c>.</summary>
    public static IEndpointRouteBuilder MapModuloCartoes(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        return rotas;
    }
}
