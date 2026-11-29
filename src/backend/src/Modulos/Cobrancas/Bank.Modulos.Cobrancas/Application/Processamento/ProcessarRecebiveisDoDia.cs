using System.Diagnostics;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Processamento;

/// <summary>O que uma rodada da rotina de recebíveis fez.</summary>
internal sealed record ResumoProcessamento(int RecebiveisLiquidados, int Falhas)
{
    public static readonly ResumoProcessamento Vazio = new(0, 0);
}

/// <summary>
/// Rotina diária de recebíveis (specs/014-cartao-credito-cobrancas, FR-022, FR-023, research R7;
/// specs/021-modulo-cartoes, FR-014a, research R9): em dia útil, liquida os recebíveis devidos. Seleciona por estado e
/// data, então repetir, atrasar ou rodar em várias instâncias não duplica. Cada item tem a própria transação. O
/// lançamento de compras e a liberação de faturas são da rotina de Cartões, que não depende desta.
/// </summary>
internal sealed partial class ProcessarRecebiveisDoDia(
    IRecebivelRepositorio recebiveis,
    IMovimentacaoContas movimentacao,
    IUnidadeDeCobrancas unidade,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasProcessamentoRecebiveis metricas,
    ILogger<ProcessarRecebiveisDoDia> logger)
{
    public const string NomeFonte = "Bank.Processamento";
    public const string NomeSpan = "processamento diario";

    private static readonly ActivitySource Fonte = new(NomeFonte);

    public async Task<ResumoProcessamento> ExecutarAsync(CancellationToken cancellationToken)
    {
        var hoje = calendario.Hoje(relogio.GetUtcNow()).Data;
        if (!CalendarioBancario.EhDiaUtil(hoje))
        {
            return ResumoProcessamento.Vazio;
        }

        var devidos = await recebiveis.ListarDevidosAsync(hoje, cancellationToken);
        if (devidos.Count == 0)
        {
            return ResumoProcessamento.Vazio;
        }

        using var atividade = Fonte.StartActivity(NomeSpan);
        var inicio = relogio.GetTimestamp();
        var (liquidados, falhas) = (0, 0);

        foreach (var recebivelId in devidos)
        {
            try
            {
                if (await LiquidarAsync(recebivelId, hoje, cancellationToken))
                {
                    liquidados++;
                    metricas.RegistrarLiquidado();
                }
            }
            catch (Exception excecao) when (!cancellationToken.IsCancellationRequested)
            {
                falhas++;
                metricas.RegistrarFalha(MetricasProcessamentoRecebiveis.EtapaLiquidacao);
                LogFalha(logger, excecao, MetricasProcessamentoRecebiveis.EtapaLiquidacao, recebivelId.Valor);
            }
        }

        var duracao = relogio.GetElapsedTime(inicio);
        metricas.RegistrarExecucao(falhas > 0, duracao);
        LogConcluido(logger, hoje, liquidados, falhas, duracao.TotalMilliseconds);
        return new ResumoProcessamento(liquidados, falhas);
    }

    /// <summary>Credita o recebível devido; falso se outra instância ou uma antecipação já o resolveu.</summary>
    private async Task<bool> LiquidarAsync(RecebivelId recebivelId, DateOnly hoje, CancellationToken cancellationToken)
    {
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var agora = relogio.AgoraEmMicrossegundos();
            var bloqueado = await recebiveis.BloquearAsync(recebivelId, cancellationToken);
            if (bloqueado is null || !bloqueado.Recebivel.Liquidar(hoje, agora))
            {
                await unidade.DesfazerAsync(cancellationToken);
                return false;
            }

            // Crédito pelo contrato de Contas (specs/019-modulo-contas, research R6).
            await movimentacao.CreditarAsync(bloqueado.Recebivel.CreditoNaCarteira(bloqueado.DescricaoCobranca, agora), cancellationToken);
            await unidade.ConfirmarAsync(cancellationToken);
            return true;
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Processamento de {Dia}: {RecebiveisLiquidados} recebível(is) liquidado(s), {Falhas} falha(s), {DuracaoMs} ms")]
    private static partial void LogConcluido(ILogger logger, DateOnly dia, int recebiveisLiquidados, int falhas, double duracaoMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha no processamento diário, etapa {Etapa}, item {ItemId}; será tentado de novo na próxima rodada")]
    private static partial void LogFalha(ILogger logger, Exception excecao, string etapa, Guid itemId);
}
