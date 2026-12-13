using Bank.Modulos.Cartoes;
using Bank.Modulos.Cobrancas;
using Bank.Modulos.Contas;
using Bank.Modulos.Identidade;
using Bank.Modulos.Notificacoes;
using Bank.Modulos.Transferencias;

namespace Bank.Api.Modulos;

/// <summary>
/// Ponto único de registro dos módulos na API (constituição v1.3.0, Princípio VIII; specs/017-modulos-fundacao,
/// contracts/formato-modulo.md 1.1.0). Chamado no Program depois do registro da mensageria, sem mudar a ordem dele.
/// Incluir um módulo é uma linha em cada método:
/// <code>
/// servicos.AddModulo&lt;Nome&gt;(configuracao).AddModulo&lt;Nome&gt;Api(configuracao);   // em AddModulos ("Api" só se o módulo tiver)
/// rotas.MapModulo&lt;Nome&gt;();                                                    // em MapModulos
/// </code>
/// A API só conhece a classe Modulo&lt;Nome&gt; e o contrato público de cada módulo (regra MOD-06).
/// </summary>
public static class RegistroModulos
{
    /// <summary>Serviços de cada módulo.</summary>
    public static IServiceCollection AddModulos(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddModuloIdentidade(configuracao).AddModuloIdentidadeApi(configuracao); // specs/018-modulo-identidade
        servicos.AddModuloContas(configuracao).AddModuloContasApi(configuracao); // specs/019-modulo-contas
        servicos.AddModuloTransferencias(configuracao).AddModuloTransferenciasApi(configuracao); // specs/020-modulo-transferencias
        servicos.AddModuloCartoes(configuracao).AddModuloCartoesApi(configuracao); // specs/021-modulo-cartoes
        servicos.AddModuloCobrancas(configuracao).AddModuloCobrancasApi(configuracao); // specs/022-modulo-cobrancas
        servicos.AddModuloNotificacoes(configuracao).AddModuloNotificacoesApi(configuracao); // specs/023-modulo-notificacoes

        return servicos;
    }

    /// <summary>Endpoints de cada módulo.</summary>
    public static IEndpointRouteBuilder MapModulos(this IEndpointRouteBuilder rotas)
    {
        rotas.MapModuloIdentidade();
        rotas.MapModuloContas();
        rotas.MapModuloTransferencias();
        rotas.MapModuloCartoes();
        rotas.MapModuloCobrancas();
        rotas.MapModuloNotificacoes(); // specs/028-notificacoes-clientes
        return rotas;
    }
}
