using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Estornos;
using Bank.Modulos.Cartoes.Application.Faturas;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Application.Processamento;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Endpoints;
using Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Mensageria;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia.Migrations;
using Bank.Modulos.Cartoes.Infrastructure.Processamento;
using Bank.Modulos.Cartoes.Infrastructure.Seguranca;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel.Infrastructure.Hospedagem;
using Bank.SharedKernel.Infrastructure.Mensageria;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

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

    /// <summary>Registro comum à API e ao Worker: persistência, repositórios e unidade de Cartões.</summary>
    public static IServiceCollection AddModuloCartoes(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddBancoCompartilhado(configuracao)
            .AddContextoDeDados<CartoesDbContext>(npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", CartoesDbContext.Schema));

        servicos.TryAddSingleton(TimeProvider.System);
        servicos.TryAddSingleton<CalendarioBrasilia>();
        servicos.AddMetrics();
        servicos.TryAddSingleton<MetricasCartoes>();

        servicos.AddScoped<ICartaoRepositorio, CartaoRepositorio>();
        servicos.AddScoped<IFaturaRepositorio, FaturaRepositorio>();
        servicos.AddScoped<IFaturaConsultas, FaturaConsultas>();
        servicos.AddScoped<IUnidadeDeCartoes, UnidadeDeCartoes>();

        // Estorno e apuração de créditos (specs/027-pagamento-parcial-estorno): a API paga e adianta, o Worker libera faturas.
        servicos.AddScoped<IEstornoRepositorio, EstornoRepositorio>();
        servicos.AddScoped<LiberacaoDeLimite>();
        servicos.AddScoped<ApuracaoNoFechamento>();

        return servicos;
    }

    /// <summary>
    /// Só na API: opções do cartão e chave de derivação (validadas na inicialização), métricas, casos de uso, o contrato
    /// público e a inscrição do contexto no coordenador de migrations (specs/024-remover-nucleo-antigo, R8).
    /// </summary>
    public static IServiceCollection AddModuloCartoesApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddOptions<CartoesOptions>().BindConfiguration(CartoesOptions.Secao).ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<CartoesOptions>, ValidadorCartoesOptions>();

        // Dados do cartão derivados, nunca gravados (specs/014-cartao-credito-cobrancas, research R1)
        servicos.AddOptions<ChaveCartoesOptions>().BindConfiguration(ChaveCartoesOptions.Secao).ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<ChaveCartoesOptions>, ValidadorChaveCartoesOptions>();
        servicos.AddSingleton<IDadosCartao, DadosCartaoHmac>();

        // Bandeira externa (specs/025-bandeira-externa, R5); o Worker registra o mesmo cliente.
        servicos.AddClienteBandeira();

        servicos.AddScoped<RegistroNaBandeira>();
        servicos.AddScoped<SolicitarCartao>();
        servicos.AddScoped<ObterMeuCartao>();
        servicos.AddScoped<ConsultarOpcoesParcelamento>();
        servicos.AddScoped<ExibirDadosCartao>();
        servicos.AddScoped<ListarFaturas>();
        servicos.AddScoped<ObterFatura>();
        servicos.AddScoped<PagarFatura>();
        servicos.AddScoped<SimularPagamento>();

        // Contrato público, usado pelo pagamento de cobrança (research R2).
        servicos.AddScoped<IPagamentosCartoes, PagamentosCartoes>();
        servicos.AddScoped<IConsultasCartoes, ConsultasCartoes>(); // lê o cartão desde o contrato 1.3.0 (spec 028)
        servicos.AddScoped<IEstornosCartoes, EstornosCartoes>();

        servicos.AddMigracoesNaInicializacao<CartoesDbContext>(HistoricoDaMain.Ids);

        return servicos;
    }

    /// <summary>
    /// Só no Worker: a rotina diária de lançamento de compras e liberação de faturas (research R9, R10), a rotina de
    /// registro dos pendentes e os avisos à bandeira (specs/025-bandeira-externa, R6, R7), e as rotinas do estorno
    /// (specs/027-pagamento-parcial-estorno, R6, R7). <c>IReacaoEstorno</c> vem do módulo Cobranças.
    /// </summary>
    public static IServiceCollection AddModuloCartoesWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddSingleton<MetricasProcessamentoCartoes>();
        servicos.AddScoped<ProcessarCartoesDoDia>();
        servicos.AddRotinaDiaria<ProcessamentoCartoesHospedado>();

        // Bandeira externa (specs/025-bandeira-externa, R6, R7): o mesmo cliente da API, a derivação do número para o
        // registro dos pendentes e os consumidores dos avisos, com a nova tentativa longa da assinatura.
        servicos.AddOptions<CartoesOptions>().BindConfiguration(CartoesOptions.Secao).ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<CartoesOptions>, ValidadorCartoesOptions>();
        servicos.AddOptions<ChaveCartoesOptions>().BindConfiguration(ChaveCartoesOptions.Secao).ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<ChaveCartoesOptions>, ValidadorChaveCartoesOptions>();
        servicos.AddSingleton<IDadosCartao, DadosCartaoHmac>();
        servicos.AddClienteBandeira();
        servicos.AddScoped<RegistroNaBandeira>();
        servicos.AddScoped<RegistrarCartoesPendentes>();
        servicos.AddHostedService<RegistroPendentesHospedado>();
        servicos.AddScoped<AvisosBandeira>();

        var bandeira = new BandeiraOptions();
        configuracao.GetSection(BandeiraOptions.Secao).Bind(bandeira);
        var intervalos = bandeira.Intervalos;
        servicos.AddEntradaDeEventos<ManipuladorCompraRegistrada>(AssinaturasCartoes.CompraRegistrada(intervalos));
        servicos.AddEntradaDeEventos<ManipuladorFaturaPaga>(AssinaturasCartoes.FaturaPaga(intervalos));
        servicos.AddEntradaDeEventos<ManipuladorFaturaVencida>(AssinaturasCartoes.FaturaVencida(intervalos));

        // Estorno (specs/027-pagamento-parcial-estorno, R4, R6, R7): envio à bandeira, liberação de limite, avisos e expiração.
        servicos.AddEntradaDeEventos<ManipuladorEstornoSolicitado>(AssinaturasCartoes.EstornoSolicitado(intervalos));
        servicos.AddEntradaDeEventos<ManipuladorLimiteLiberado>(AssinaturasCartoes.LimiteLiberado(intervalos));
        servicos.AddScoped<ReceberAvisoEstorno>();
        servicos.AddScoped<ExpirarEstornos>();
        servicos.AddHostedService<AvisosEstornoHospedado>();
        servicos.AddHostedService<ExpiracaoEstornosHospedada>();

        return servicos;
    }

    /// <summary>As rotas de <c>/api/v1/cartoes</c> e <c>/api/v1/faturas</c> (research R14).</summary>
    public static IEndpointRouteBuilder MapModuloCartoes(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        rotas.MapCartoesEndpoints();
        rotas.MapFaturasEndpoints();
        return rotas;
    }
}
