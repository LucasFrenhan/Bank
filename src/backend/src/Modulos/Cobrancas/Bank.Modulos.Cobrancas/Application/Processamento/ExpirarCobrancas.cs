using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Processamento;

/// <summary>O que uma rodada da expiração fez.</summary>
internal sealed record ResumoExpiracao(int Expiradas, int Falhas);

/// <summary>
/// Registra a expiração das cobranças direcionadas sem resposta e publica <c>cobranca.expirada</c>
/// (specs/030-cobrancas-recebidas, US5; FR-004, FR-025; R8), todo dia, inclusive sem expediente bancário. As consultas e as
/// ações já tratam a vencida como expirada; aqui a situação é gravada e o lojista, avisado. Cada cobrança tem a própria
/// transação e é conferida de novo com o bloqueio: repetir, atrasar ou rodar em várias instâncias não duplica.
/// </summary>
internal sealed partial class ExpirarCobrancas(
    ICobrancaRepositorio cobrancas,
    IConsultasIdentidade identidade,
    IUnidadeDeCobrancas unidade,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasProcessamentoRecebiveis metricas,
    ILogger<ExpirarCobrancas> logger)
{
    public async Task<ResumoExpiracao> ExecutarAsync(CancellationToken cancellationToken)
    {
        var hoje = calendario.Hoje(relogio.GetUtcNow()).Data;
        var (expiradas, falhas) = (0, 0);

        foreach (var cobrancaId in await cobrancas.ListarVencidasAsync(hoje, cancellationToken))
        {
            try
            {
                if (await ExpirarAsync(cobrancaId, hoje, cancellationToken))
                {
                    expiradas++;
                    metricas.RegistrarCobrancaExpirada();
                    LogExpirada(logger, cobrancaId.Valor);
                }
            }
            catch (Exception excecao) when (!cancellationToken.IsCancellationRequested)
            {
                falhas++;
                metricas.RegistrarFalha(MetricasProcessamentoRecebiveis.EtapaExpiracao);
                LogFalha(logger, excecao, cobrancaId.Valor);
            }
        }

        return new ResumoExpiracao(expiradas, falhas);
    }

    /// <summary>Falso se outra instância já a expirou ou se ela foi encerrada enquanto a rodada esperava o bloqueio.</summary>
    private async Task<bool> ExpirarAsync(CobrancaId cobrancaId, DateOnly hoje, CancellationToken cancellationToken)
    {
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cobranca = await cobrancas.BloquearAsync(cobrancaId, cancellationToken);
            if (cobranca is not { Status: StatusCobranca.Pendente, DestinatarioUsuarioId: { } destinatariaId })
            {
                await unidade.DesfazerAsync(cancellationToken);
                return false;
            }

            var destinataria = await identidade.ObterTitularAsync(destinatariaId, cancellationToken)
                ?? throw new InvalidOperationException("A destinatária da cobrança não foi encontrada.");
            if (!cobranca.Expirar(relogio.AgoraEmMicrossegundos(), hoje, destinataria.NomeCompleto))
            {
                await unidade.DesfazerAsync(cancellationToken);
                return false;
            }

            cobrancas.PublicarEncerramento(cobranca);
            await unidade.ConfirmarAsync(cancellationToken);
            return true;
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cobrança {CobrancaId} expirada sem resposta")]
    private static partial void LogExpirada(ILogger logger, Guid cobrancaId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao expirar a cobrança {CobrancaId}; será tentado de novo na próxima rodada")]
    private static partial void LogFalha(ILogger logger, Exception excecao, Guid cobrancaId);
}
