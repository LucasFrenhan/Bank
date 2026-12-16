using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Application.Processamento;
using Bank.Modulos.Cobrancas.Application.Recebiveis;
using Bank.Modulos.Cobrancas.Endpoints;
using Bank.Modulos.Cobrancas.Infrastructure.Persistencia;
using Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Migrations;
using Bank.Modulos.Cobrancas.Infrastructure.Processamento;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel.Infrastructure.Hospedagem;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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

        servicos.AddBancoCompartilhado(configuracao)
            .AddContextoDeDados<CobrancasDbContext>(npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", CobrancasDbContext.Schema));

        servicos.TryAddSingleton(TimeProvider.System);
        servicos.TryAddSingleton<CalendarioBrasilia>();
        servicos.AddMetrics();

        servicos.AddScoped<ICobrancaRepositorio, CobrancaRepositorio>();
        servicos.AddScoped<ICobrancaConsultas, CobrancaConsultas>();
        servicos.AddScoped<IRecebivelRepositorio, RecebivelRepositorio>();
        servicos.AddScoped<IRecebivelConsultas, RecebivelConsultas>();
        servicos.AddScoped<IUnidadeDeCobrancas, UnidadeDeCobrancas>();

        // Efeito do estorno no cobrador, chamado por Cartões na transação da decisão (specs/027-pagamento-parcial-estorno, R5).
        servicos.AddScoped<IReacaoEstorno, ReacaoEstorno>();

        return servicos;
    }

    /// <summary>
    /// Só na API: métricas, casos de uso e a inscrição do contexto no coordenador de
    /// migrations (specs/024-remover-nucleo-antigo, R8).
    /// </summary>
    public static IServiceCollection AddModuloCobrancasApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddSingleton<MetricasCobrancas>();

        servicos.AddScoped<EmitirCobranca>();
        servicos.AddScoped<ConsultarCobranca>();
        servicos.AddScoped<ConsultarCobrancaPorCodigo>();
        servicos.AddScoped<ListarMinhasCobrancas>();
        servicos.AddScoped<ListarCobrancasRecebidas>(); // specs/030-cobrancas-recebidas
        servicos.AddScoped<RecusarCobranca>(); // specs/030-cobrancas-recebidas
        servicos.AddScoped<CancelarCobranca>();
        servicos.AddScoped<PagarCobranca>();
        servicos.AddScoped<AprovarCobranca>(); // specs/028-notificacoes-clientes (R7)
        servicos.AddScoped<ListarRecebiveis>();
        servicos.AddScoped<ObterRecebivel>();
        servicos.AddScoped<AnteciparRecebivel>();
        servicos.AddScoped<InformacoesEstorno>();
        servicos.AddScoped<SolicitarEstorno>();

        servicos.AddMigracoesNaInicializacao<CobrancasDbContext>(HistoricoDaMain.Ids);

        return servicos;
    }

    /// <summary>
    /// Só no Worker: a rotina diária de liquidação de recebíveis (research R11) e a de expiração das cobranças direcionadas
    /// (specs/030-cobrancas-recebidas, R8).
    /// </summary>
    public static IServiceCollection AddModuloCobrancasWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddSingleton<MetricasProcessamentoRecebiveis>();
        servicos.AddScoped<ProcessarRecebiveisDoDia>();
        servicos.AddRotinaDiaria<ProcessamentoRecebiveisHospedado>();
        servicos.AddScoped<ExpirarCobrancas>();
        servicos.AddRotinaDiaria<ExpiracaoCobrancasHospedada>();

        return servicos;
    }

    /// <summary>As rotas de <c>/api/v1/cobrancas</c> e <c>/api/v1/recebiveis</c>.</summary>
    public static IEndpointRouteBuilder MapModuloCobrancas(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        rotas.MapCobrancasEndpoints();
        rotas.MapRecebiveisEndpoints();
        return rotas;
    }
}
