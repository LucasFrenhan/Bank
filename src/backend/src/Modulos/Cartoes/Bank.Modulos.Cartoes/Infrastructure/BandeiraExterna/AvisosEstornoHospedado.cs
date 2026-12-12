using System.Diagnostics;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Estornos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;

/// <summary>
/// Rotina do Worker que busca os avisos de decisão de estorno na bandeira (specs/027-pagamento-parcial-estorno, R6) a
/// cada <see cref="EstornoCartoesOptions.IntervaloAvisos"/>, com um span por rodada. Cada aviso é processado num escopo e
/// numa transação próprios e só depois tem o recebimento confirmado; uma falha deixa o aviso para a próxima rodada.
/// </summary>
internal sealed partial class AvisosEstornoHospedado(
    IServiceScopeFactory escopos,
    IOptions<CartoesOptions> opcoes,
    ILogger<AvisosEstornoHospedado> logger) : BackgroundService
{
    public const string NomeSpan = "avisos de estorno";

    private static readonly ActivitySource Fonte = new(ModuloCartoes.NomeFonteProcessamento);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var configuracao = opcoes.Value.Estorno;
        if (!configuracao.Habilitado)
        {
            return;
        }

        using var temporizador = new PeriodicTimer(configuracao.IntervaloAvisos);
        do
        {
            try
            {
                await RodadaAsync(configuracao.Lote, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFalha(logger, ex);
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Uma busca e o processamento dos avisos dela.</summary>
    internal async Task RodadaAsync(int lote, CancellationToken cancellationToken)
    {
        using var atividade = Fonte.StartActivity(NomeSpan);
        await using var escopo = escopos.CreateAsyncScope();
        var bandeira = escopo.ServiceProvider.GetRequiredService<IBandeira>();
        if (await bandeira.ListarAvisosEstornoAsync(lote, cancellationToken) is not AvisosEstornoNaBandeira lista)
        {
            atividade?.SetTag("interrompida", true);
            return;
        }

        var processados = 0;
        foreach (var aviso in lista.Avisos)
        {
            DesfechoAvisoEstorno desfecho;
            try
            {
                await using var escopoDoAviso = escopos.CreateAsyncScope();
                desfecho = await escopoDoAviso.ServiceProvider.GetRequiredService<ReceberAvisoEstorno>().ProcessarAsync(aviso, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFalhaNoAviso(logger, ex, aviso.AvisoId.Valor);
                continue;
            }

            if (desfecho == DesfechoAvisoEstorno.Adiado)
            {
                continue;
            }

            processados++;
            if (await bandeira.ConfirmarAvisoEstornoAsync(aviso.AvisoId, cancellationToken) is not RecebimentoAvisoConfirmado)
            {
                atividade?.SetTag("interrompida", true);
                break; // o aviso volta na próxima busca e é reconhecido como já processado.
            }
        }

        atividade?.SetTag("avisos", lista.Avisos.Count);
        if (lista.Avisos.Count > 0)
        {
            LogRodada(logger, lista.Avisos.Count, processados);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Avisos de estorno: {Recebidos} recebido(s), {Processados} processado(s)")]
    private static partial void LogRodada(ILogger logger, int recebidos, int processados);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha no aviso de estorno {AvisoId}; será tentado de novo na próxima busca")]
    private static partial void LogFalhaNoAviso(ILogger logger, Exception ex, Guid avisoId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha na busca de avisos de estorno; será tentada de novo na próxima rodada")]
    private static partial void LogFalha(ILogger logger, Exception ex);
}
