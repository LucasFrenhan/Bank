using System.Net.Http.Headers;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;

namespace Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;

/// <summary>
/// Registro do cliente da bandeira, comum à API e ao Worker (specs/025-bandeira-externa, R5, R10, R11): opções validadas
/// na partida, <c>SocketsHttpHandler</c> com a validação de TLS e o pipeline de resiliência (tempo total, nova tentativa
/// só em falha transitória, circuit breaker e tempo por tentativa). O circuito é por processo.
/// </summary>
internal static class RegistroClienteBandeira
{
    public static IServiceCollection AddClienteBandeira(this IServiceCollection servicos)
    {
        servicos.AddOptions<BandeiraOptions>().BindConfiguration(BandeiraOptions.Secao).ValidateOnStart();
        servicos.AddSingleton<IValidateOptions<BandeiraOptions>, ValidadorBandeiraOptions>();

        servicos.AddHttpClient<IBandeira, ClienteBandeira>(ClienteBandeira.NomeCliente, (provedor, http) =>
            {
                var opcoes = provedor.GetRequiredService<IOptions<BandeiraOptions>>().Value;
                http.BaseAddress = new Uri(opcoes.Url!.ToString().TrimEnd('/') + "/");
                http.DefaultRequestHeaders.Add(ContratoBandeira.CabecalhoChave, opcoes.ChaveApi);
                http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                // O pipeline de resiliência controla o tempo; o do HttpClient fica só como rede de segurança.
                http.Timeout = opcoes.TempoTotal + TimeSpan.FromSeconds(5);
            })
            .ConfigurePrimaryHttpMessageHandler(provedor => new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                SslOptions =
                {
                    RemoteCertificateValidationCallback = ValidacaoCertificadoBandeira.Criar(
                        provedor.GetRequiredService<IOptions<BandeiraOptions>>(),
                        provedor.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ValidacaoCertificadoBandeira))),
                },
            })
            // Nenhum cabeçalho em log (X-Api-Key), e o corpo nunca é registrado (R12, FR-031).
            .RedactLoggedHeaders(_ => true)
            .AddResilienceHandler("bandeira", (pipeline, contexto) =>
            {
                var opcoes = contexto.ServiceProvider.GetRequiredService<IOptions<BandeiraOptions>>().Value;
                pipeline.AddTimeout(opcoes.TempoTotal);
                if (opcoes.NovasTentativas > 0)
                {
                    // Só falha transitória (rede, 408, 429, 5xx, tempo esgotado): o padrão do HttpRetryStrategyOptions.
                    pipeline.AddRetry(new HttpRetryStrategyOptions
                    {
                        MaxRetryAttempts = opcoes.NovasTentativas,
                        Delay = opcoes.EsperaNovaTentativa,
                        BackoffType = DelayBackoffType.Constant,
                        UseJitter = true,
                    });
                }

                pipeline
                    .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                    {
                        FailureRatio = opcoes.CircuitoProporcaoFalhas,
                        SamplingDuration = opcoes.CircuitoJanela,
                        MinimumThroughput = opcoes.CircuitoMinimoChamadas,
                        BreakDuration = opcoes.CircuitoPausa,
                    })
                    .AddTimeout(opcoes.TempoPorTentativa);
            });

        return servicos;
    }
}
