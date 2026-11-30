using Bank.Modulos.Identidade.Application.Abstracoes;
using Bank.Modulos.Identidade.Application.Autenticacao;
using Bank.Modulos.Identidade.Application.Observabilidade;
using Bank.Modulos.Identidade.Application.Usuarios;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Endpoints;
using Bank.Modulos.Identidade.Endpoints.Seguranca;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Seguranca;
using Bank.Modulos.Identidade.Infrastructure.Sessoes;
using Bank.SharedKernel.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Identidade;

/// <summary>
/// Ponto de registro do módulo Identidade (specs/017-modulos-fundacao, contracts/formato-modulo.md 1.1.0;
/// specs/018-modulo-identidade, research R8). Único tipo público fora do contrato.
/// </summary>
public static class ModuloIdentidade
{
    /// <summary>Registro comum à API e ao Worker: persistência, sessões, métricas e consultas.</summary>
    public static IServiceCollection AddModuloIdentidade(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddBancoCompartilhado(configuracao)
            .AddContextoDeDados<IdentidadeDbContext>(npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", IdentidadeDbContext.Schema));

        servicos.AddOptions<SessaoOptions>().BindConfiguration(SessaoOptions.Secao).ValidateOnStart();
        servicos.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SessaoOptions>, ValidadorSessaoOptions>());

        servicos.AddMetrics();
        servicos.TryAddSingleton(TimeProvider.System);
        servicos.TryAddSingleton<MetricasUsuarios>();

        servicos.AddScoped<IConsultasIdentidade, ConsultasIdentidade>();
        servicos.AddScoped<IUsuarioRepositorio, UsuarioRepositorio>();
        servicos.AddScoped<SessaoRepositorio>();
        servicos.AddScoped<ISessaoRepositorio>(sp => sp.GetRequiredService<SessaoRepositorio>());
        servicos.AddScoped<ILimpezaSessoes>(sp => sp.GetRequiredService<SessaoRepositorio>());

        return servicos;
    }

    /// <summary>
    /// Só na API: JWT (a chave só existe na API), hash de senha, casos de uso, autenticação, políticas e migrations do
    /// módulo. A API registra também a porta <see cref="ICarteiraDoTitular"/>, implementada pelo módulo Contas
    /// (specs/019-modulo-contas, research R9).
    /// </summary>
    public static IServiceCollection AddModuloIdentidadeApi(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        // Segurança (specs/003-usuarios-carteiras, research R3 e R4; specs/016-sessao-refresh-token, R1)
        servicos.AddOptions<JwtOptions>().BindConfiguration(JwtOptions.Secao).ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<JwtOptions>, ValidadorJwtOptions>();
        servicos.AddSingleton<IHasherSenha, HasherSenhaIdentity>();
        servicos.AddSingleton<IEmissorToken, EmissorTokenJwt>();
        servicos.AddSingleton<IGeradorCredencial, GeradorCredencialAleatoria>();
        servicos.AddSingleton<HashSenhaFicticio>();

        servicos.AddScoped<Autenticar>();
        servicos.AddScoped<RenovarSessao>();
        servicos.AddScoped<EncerrarSessao>();
        servicos.AddScoped<ObterTitular>();
        servicos.AddScoped<ICadastroIdentidade, CadastroIdentidade>();
        servicos.AddScoped<RegistrarUsuario>();

        AutenticacaoJwt.Adicionar(servicos);
        PoliticasAutorizacao.Adicionar(servicos);

        // Depois do serviço de migrations do núcleo antigo, registrado antes pelo host (research R11).
        servicos.AddOptions<PersistenciaIdentidadeOptions>().BindConfiguration(PersistenciaIdentidadeOptions.Secao);
        servicos.AddHostedService<MigracoesIdentidadeNaInicializacao>();

        return servicos;
    }

    /// <summary>Só no Worker: limpeza periódica das sessões encerradas (specs/016-sessao-refresh-token, research R8).</summary>
    public static IServiceCollection AddModuloIdentidadeWorker(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddScoped<LimparSessoes>();
        servicos.AddOptions<LimpezaSessoesOptions>().BindConfiguration(LimpezaSessoesOptions.Secao).ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<LimpezaSessoesOptions>, ValidadorLimpezaSessoesOptions>();
        servicos.AddHostedService<LimpezaSessoesHospedado>();

        return servicos;
    }

    /// <summary>Endpoints de login, renovação, saída e dados do titular.</summary>
    public static IEndpointRouteBuilder MapModuloIdentidade(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);

        rotas.MapAutenticacao();
        rotas.MapUsuarios();
        return rotas;
    }
}
