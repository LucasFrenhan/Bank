using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.Modulos.Cobrancas;

/// <summary>
/// Ponto de registro do módulo Cobranças (specs/017-modulos-fundacao, contracts/formato-modulo.md 1.1.0;
/// specs/022-modulo-cobrancas, research R8, R12). Único tipo público fora do contrato.
/// </summary>
public static class ModuloCobrancas
{
    /// <summary>
    /// Medidor das métricas de cobranças e recebíveis, para a exportação da API. É <c>Bank.Cartoes</c> por herança da
    /// spec 014: renomeá-lo mudaria os painéis (research R10).
    /// </summary>
    public const string NomeMedidor = "Bank.Cartoes";

    /// <summary>Medidor das métricas da rotina de liquidação, para a exportação do Worker (research R10).</summary>
    public const string NomeMedidorProcessamento = "Bank.Processamento";

    /// <summary>Fonte dos spans da rotina de liquidação, para a exportação do Worker (research R10).</summary>
    public const string NomeFonteProcessamento = "Bank.Processamento";

    /// <summary>Registro comum à API e ao Worker: persistência, repositórios, consultas e unidade de Cobranças.</summary>
    public static IServiceCollection AddModuloCobrancas(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Só na API: calendário, métricas, casos de uso e as migrations do módulo.</summary>
    public static IServiceCollection AddModuloCobrancasApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>Só no Worker: a rotina diária de liquidação de recebíveis (research R11).</summary>
    public static IServiceCollection AddModuloCobrancasWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        return servicos;
    }

    /// <summary>As rotas de <c>/api/v1/cobrancas</c> e <c>/api/v1/recebiveis</c>.</summary>
    public static IEndpointRouteBuilder MapModuloCobrancas(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        return rotas;
    }
}
