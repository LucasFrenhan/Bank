using System.Diagnostics;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Estornos;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Application.Processamento;

/// <summary>O que uma rodada da rotina de Cartões fez.</summary>
internal sealed record ResumoProcessamentoCartoes(
    int ComprasLancadas, int FaturasLiberadas, int Falhas, int InadimplenciasAvisadas = 0, int FaturasEncerradas = 0, int LembretesEnviados = 0)
{
    public static readonly ResumoProcessamentoCartoes Vazio = new(0, 0, 0);
}

/// <summary>
/// Rotina diária de Cartões (specs/014-cartao-credito-cobrancas, FR-022, FR-023, research R7; specs/021-modulo-cartoes,
/// FR-014a, research R9): em dia útil de Brasília, libera as faturas fechadas e não pagas. Desde a spec 026 (research R1)
/// a compra é lançada na aprovação; aqui só se lançam as compras legadas, aprovadas antes disso.
/// Desde a specs/027-pagamento-parcial-estorno (research R3, R4), a liberação apura os créditos de estorno: a sobra vai
/// para a fatura seguinte, o crédito usado libera limite e a fatura sem valor a pagar é encerrada, não liberada (FR-017).
/// Seleciona por estado e data, então repetir, atrasar ou rodar em várias instâncias não duplica. Cada cartão tem a
/// própria transação, com ele bloqueado. Não chama nem depende da rotina de recebíveis.
/// Desde a specs/028-notificacoes-clientes (research R4), a liberação grava <c>cartoes.fatura-liberada</c> e uma etapa
/// nova, depois da liberação e antes da inadimplência, grava <c>cartoes.lembrete-vencimento-gerado</c> uma vez por fatura
/// perto do vencimento, com o marcador na fatura.
/// </summary>
internal sealed partial class ProcessarCartoesDoDia(
    ICartaoRepositorio cartoes,
    IFaturaRepositorio faturas,
    IUnidadeDeCartoes unidade,
    ISaidaDeEventos saida,
    ApuracaoNoFechamento apuracao,
    IOptionsMonitor<CartoesOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasProcessamentoCartoes metricas,
    ILogger<ProcessarCartoesDoDia> logger)
{
    public const string NomeFonte = "Bank.Processamento";
    public const string NomeSpan = "processamento diario";
    public const string EtapaInadimplencia = "inadimplencia";
    public const string EtapaLembrete = "lembrete-vencimento";

    private static readonly ActivitySource Fonte = new(NomeFonte);

    public async Task<ResumoProcessamentoCartoes> ExecutarAsync(CancellationToken cancellationToken)
    {
        var hoje = calendario.Hoje(relogio.GetUtcNow()).Data;
        if (!CalendarioBancario.EhDiaUtil(hoje))
        {
            return ResumoProcessamentoCartoes.Vazio;
        }

        var antecedencia = opcoes.CurrentValue.AntecedenciaLembreteDias;
        var cartoesAProcessar = await faturas.ListarCartoesAProcessarAsync(hoje, cancellationToken);
        var cartoesInadimplentes = await faturas.ListarCartoesComInadimplenciaAAvisarAsync(hoje, cancellationToken);
        var cartoesComLembrete = await faturas.ListarCartoesComLembreteAEnviarAsync(hoje, antecedencia, cancellationToken);
        if (cartoesAProcessar.Count == 0 && cartoesInadimplentes.Count == 0 && cartoesComLembrete.Count == 0)
        {
            return ResumoProcessamentoCartoes.Vazio;
        }

        using var atividade = Fonte.StartActivity(NomeSpan);
        var inicio = relogio.GetTimestamp();
        var (lancadas, liberadas, encerradas, falhas) = (0, 0, 0, 0);

        foreach (var cartaoId in cartoesAProcessar)
        {
            try
            {
                var (compras, faturasDoCartao, encerradasDoCartao) = await LancarELiberarAsync(cartaoId, hoje, cancellationToken);
                lancadas += compras;
                liberadas += faturasDoCartao;
                encerradas += encerradasDoCartao;
                metricas.RegistrarLancamentos(compras, faturasDoCartao);
            }
            catch (Exception excecao) when (!cancellationToken.IsCancellationRequested)
            {
                falhas++;
                metricas.RegistrarFalha();
                LogFalha(logger, excecao, MetricasProcessamentoCartoes.EtapaLancamento, cartaoId.Valor);
            }
        }

        // Faturas liberadas agora e já dentro da antecedência também entram: a consulta é refeita depois da liberação.
        var lembretes = 0;
        foreach (var cartaoId in await faturas.ListarCartoesComLembreteAEnviarAsync(hoje, antecedencia, cancellationToken))
        {
            try
            {
                var doCartao = await AvisarVencimentoProximoAsync(cartaoId, hoje, antecedencia, cancellationToken);
                lembretes += doCartao;
                metricas.RegistrarLembretes(doCartao);
            }
            catch (Exception excecao) when (!cancellationToken.IsCancellationRequested)
            {
                falhas++;
                metricas.RegistrarFalha();
                LogFalha(logger, excecao, EtapaLembrete, cartaoId.Valor);
            }
        }

        // Faturas liberadas agora e já vencidas também entram: a consulta é refeita depois do lançamento.
        var avisadas = 0;
        foreach (var cartaoId in await faturas.ListarCartoesComInadimplenciaAAvisarAsync(hoje, cancellationToken))
        {
            try
            {
                avisadas += await AvisarInadimplenciaAsync(cartaoId, hoje, cancellationToken);
            }
            catch (Exception excecao) when (!cancellationToken.IsCancellationRequested)
            {
                falhas++;
                metricas.RegistrarFalha();
                LogFalha(logger, excecao, EtapaInadimplencia, cartaoId.Valor);
            }
        }

        var duracao = relogio.GetElapsedTime(inicio);
        metricas.RegistrarExecucao(falhas > 0, duracao);
        LogConcluido(logger, hoje, lancadas, liberadas, falhas, duracao.TotalMilliseconds);
        return new ResumoProcessamentoCartoes(lancadas, liberadas, falhas, avisadas, encerradas, lembretes);
    }

    /// <summary>
    /// Grava <c>cartoes.lembrete-vencimento-gerado</c> uma vez por fatura liberada, não paga e perto do vencimento, com o
    /// cartão bloqueado e o marcador na fatura na mesma transação (specs/028-notificacoes-clientes, FR-009, FR-010; R4).
    /// </summary>
    private async Task<int> AvisarVencimentoProximoAsync(CartaoId cartaoId, DateOnly hoje, int antecedencia, CancellationToken cancellationToken)
    {
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken)
                ?? throw new InvalidOperationException("O cartão não foi encontrado para bloqueio.");

            var agora = relogio.AgoraEmMicrossegundos();
            var aAvisar = await faturas.ListarLembretesAEnviarAsync(cartaoId, hoje, antecedencia, cancellationToken);
            foreach (var fatura in aAvisar)
            {
                fatura.MarcarLembreteVencimento(agora);
                saida.Adicionar(EventosFaturaCliente.LembreteVencimento(cartao, fatura, agora));
            }

            await unidade.ConfirmarAsync(cancellationToken);
            return aAvisar.Count;
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Grava <c>cartoes.fatura-vencida</c> uma vez por fatura vencida e não paga de cartão ativo, com o cartão bloqueado
    /// (specs/025-bandeira-externa, R7; FR-009, FR-025). Cartões pendentes levam as faturas em atraso no registro.
    /// </summary>
    private async Task<int> AvisarInadimplenciaAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken)
    {
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken)
                ?? throw new InvalidOperationException("O cartão não foi encontrado para bloqueio.");
            if (cartao.CartaoBandeiraId is not { } cartaoBandeiraId)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return 0;
            }

            var agora = relogio.AgoraEmMicrossegundos();
            var vencidas = await faturas.ListarInadimplenciasAAvisarAsync(cartaoId, hoje, cancellationToken);
            foreach (var fatura in vencidas)
            {
                fatura.MarcarInadimplenciaAvisada(agora);
                saida.Adicionar(FaturaVencidaV1.Criar(cartaoBandeiraId, fatura, agora));
            }

            await unidade.ConfirmarAsync(cancellationToken);
            return vencidas.Count;
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Lança as compras de dias anteriores e, com os créditos apurados, libera ou encerra as faturas fechadas de um cartão,
    /// com ele bloqueado (R6).
    /// </summary>
    private async Task<(int Compras, int Faturas, int Encerradas)> LancarELiberarAsync(CartaoId cartaoId, DateOnly hoje, CancellationToken cancellationToken)
    {
        var (lancadas, liberadas, encerradas) = (0, 0, 0);
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken)
                ?? throw new InvalidOperationException("O cartão não foi encontrado para bloqueio.");

            var agora = relogio.AgoraEmMicrossegundos();
            foreach (var (fatura, compras) in await faturas.ListarNaoLiberadasAsync(cartaoId, cancellationToken))
            {
                var aLancar = compras.Where(c => c.DataCompra < hoje).ToList();
                foreach (var compra in aLancar)
                {
                    faturas.Adicionar(fatura.Lancar(compra, 1, compra.Valor, agora));
                }

                lancadas += aLancar.Count;
                if (fatura.Fechamento >= hoje || aLancar.Count != compras.Count)
                {
                    continue;
                }

                await apuracao.ApurarAsync(cartao, fatura, agora, cancellationToken);
                if (fatura.Total > 0)
                {
                    fatura.Liberar(hoje, agora);
                    saida.Adicionar(EventosFaturaCliente.FaturaLiberada(cartao, fatura, agora));
                    liberadas++;
                }
                else
                {
                    fatura.Encerrar(hoje, agora);
                    encerradas++;
                }
            }

            await unidade.ConfirmarAsync(cancellationToken);
            return (lancadas, liberadas, encerradas);
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Processamento de {Dia}: {ComprasLancadas} compra(s) lançada(s), {FaturasLiberadas} fatura(s) liberada(s), {Falhas} falha(s), {DuracaoMs} ms")]
    private static partial void LogConcluido(ILogger logger, DateOnly dia, int comprasLancadas, int faturasLiberadas, int falhas, double duracaoMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha no processamento diário, etapa {Etapa}, item {ItemId}; será tentado de novo na próxima rodada")]
    private static partial void LogFalha(ILogger logger, Exception excecao, string etapa, Guid itemId);
}
