using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.SharedKernel.Mensageria.Transporte;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bank.SharedKernel.Mensageria;

/// <summary>
/// Ponto de registro do bloco de mensageria, usado só pelos hosts (specs/024-remover-nucleo-antigo, research R3;
/// contracts/registro-mensageria.md). Vem antes de <c>AddModulos</c> nos dois hosts, para a ordem de gravação da
/// unidade de trabalho e a das migrations ficarem como antes (research R5 e R8).
/// </summary>
public static class RegistroMensageria
{
    /// <summary>
    /// API e Worker: contexto do outbox na conexão compartilhada (inscrito na unidade de trabalho) e
    /// <see cref="ISaidaDeEventos"/> (specs/010-mensageria-rabbitmq, R9; specs/020-modulo-transferencias, R4).
    /// </summary>
    public static IServiceCollection AddMensageria(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        // Conexão do escopo compartilhada com os contextos dos módulos (specs/018-modulo-identidade, research R2).
        servicos.AddBancoCompartilhado(configuracao).AddContextoDeDados<MensageriaDbContext>(npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", MensageriaDbContext.Schema));
        servicos.TryAddSingleton(TimeProvider.System);
        // Gravação no outbox para os módulos, na transação compartilhada (specs/020-modulo-transferencias, research R4).
        servicos.AddScoped<ISaidaDeEventos, SaidaDeEventosOutbox>();

        return servicos;
    }

    /// <summary>
    /// Só a API: inscreve o contexto do outbox nas migrations da inicialização, com o legado do núcleo antigo no
    /// <c>public</c> (specs/024-remover-nucleo-antigo, research R7 e R8).
    /// </summary>
    public static IServiceCollection AddMensageriaApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        // Primeiro inscrito: converte e migra antes dos módulos, registrados depois por AddModulos (research R8).
        servicos.AddMigracoesNaInicializacao(HistoricoDoNucleoAntigo.Ids, new LegadoDoNucleoAntigo());

        return servicos;
    }

    /// <summary>
    /// Só o Worker: opções, conexão, estado, telemetria, topologia, despachante do outbox e um consumidor por
    /// <see cref="AssinaturaDeEventos"/> registrada pelos módulos (specs/010-mensageria-rabbitmq, research R1, R3–R7;
    /// specs/024-remover-nucleo-antigo, research R4).
    /// </summary>
    public static IServiceCollection AddMensageriaWorker(this IServiceCollection servicos)
    {
        ArgumentNullException.ThrowIfNull(servicos);

        servicos.AddOptions<MensageriaOptions>().BindConfiguration(MensageriaOptions.Secao).ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<MensageriaOptions>, ValidadorMensageriaOptions>();
        servicos.TryAddSingleton(TimeProvider.System);
        servicos.AddMetrics();
        servicos.AddSingleton<TelemetriaMensageria>();
        servicos.AddSingleton<ConexaoRabbitMq>();
        servicos.AddSingleton<EstadoMensageria>();
        servicos.AddHostedService<TopologiaNaInicializacao>();
        servicos.AddHostedService<DespachanteOutbox>();
        servicos.AddSingleton(new ServicosRegistrados(servicos));
        servicos.AddHostedService<ConsumidoresDeEventos>();

        return servicos;
    }
}
