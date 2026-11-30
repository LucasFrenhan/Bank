using Bank.Modulos.Cartoes;
using Bank.Modulos.Cobrancas;
using Bank.Modulos.Contas;
using Bank.Modulos.Identidade;
using Bank.Modulos.Notificacoes;
using Bank.Modulos.Transferencias;

namespace Bank.Worker.Modulos;

/// <summary>
/// Ponto único de registro dos módulos no Worker (constituição v1.3.0, Princípio VIII; specs/017-modulos-fundacao,
/// contracts/formato-modulo.md 1.1.0). Chamado depois do registro do núcleo antigo, sem mudar a ordem dele. Incluir um
/// módulo é uma linha:
/// <code>
/// servicos.AddModulo&lt;Nome&gt;(configuracao).AddModulo&lt;Nome&gt;Worker(configuracao);
/// </code>
/// O Worker só conhece a classe Modulo&lt;Nome&gt; e o contrato público de cada módulo (regra MOD-06).
/// </summary>
public static class RegistroModulos
{
    /// <summary>Serviços e processos em segundo plano de cada módulo.</summary>
    public static IServiceCollection AddModulos(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddModuloIdentidade(configuracao).AddModuloIdentidadeWorker(configuracao); // specs/018-modulo-identidade
        servicos.AddModuloContas(configuracao).AddModuloContasWorker(configuracao); // specs/019-modulo-contas
        servicos.AddModuloTransferencias(configuracao).AddModuloTransferenciasWorker(configuracao); // specs/020-modulo-transferencias
        servicos.AddModuloCartoes(configuracao).AddModuloCartoesWorker(configuracao); // specs/021-modulo-cartoes
        servicos.AddModuloCobrancas(configuracao).AddModuloCobrancasWorker(configuracao); // specs/022-modulo-cobrancas
        servicos.AddModuloNotificacoes(configuracao).AddModuloNotificacoesWorker(configuracao); // specs/023-modulo-notificacoes

        return servicos;
    }
}
