using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Estornos;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Application.Faturas;

/// <param name="Sequencia">Opcional; sem ela, a de sequência 1 (specs/026-parcelamento-compras).</param>
/// <param name="Valor">Opcional; sem ele, o total (specs/027-pagamento-parcial-estorno, FR-001, FR-008).</param>
internal sealed record PagarFaturaComando(UsuarioId UsuarioId, string? Competencia, string? ChaveIdempotencia, string? Sequencia = null, decimal? Valor = null);

/// <summary>
/// Pagamento total da fatura com o saldo da carteira (specs/014-cartao-credito-cobrancas, US5; FR-028, FR-028a):
/// bloqueio cartão → carteira, juros do dia, débito (contrato de Contas), lançamento e o aviso à bandeira (evento <c>cartoes.fatura-paga</c>, specs/025-bandeira-externa) numa transação.
/// Antes do fechamento, é o adiantamento (specs/026-parcelamento-compras, US4; FR-016 a FR-020): sem juros e recusado com
/// fatura vencida no cartão. O bloqueio do cartão serializa o pagamento com os lançamentos (FR-020).
/// Desde a specs/027-pagamento-parcial-estorno (US1; research R1, R2), paga do mínimo ao total: o restante vai, com juros,
/// para a fatura não paga da competência seguinte (ou do ciclo de hoje), na mesma transação, e só o principal libera
/// limite (evento sempre emitido, inclusive com zero).
/// </summary>
internal sealed partial class PagarFatura(
    ICartaoRepositorio cartoes,
    IFaturaRepositorio faturas,
    IConsultasContas contas,
    IMovimentacaoContas movimentacao,
    IUnidadeDeCartoes unidade,
    ISaidaDeEventos saida,
    ApuracaoNoFechamento apuracao,
    ObterFatura obterFatura,
    IOptionsMonitor<CartoesOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasCartoes metricas,
    ILogger<PagarFatura> logger)
{
    public async Task<Resultado<DetalheFatura>> ExecutarAsync(PagarFaturaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var chave = Entradas.LerChaveIdempotencia(comando.ChaveIdempotencia);
        var competencia = CompetenciaFatura.Criar(comando.Competencia);
        var sequencia = ObterFatura.LerSequencia(comando.Sequencia);
        if (!chave.Sucesso || !competencia.Sucesso || !sequencia.Sucesso)
        {
            return Resultado.Falha<DetalheFatura>([.. chave.Erros, .. competencia.Erros, .. sequencia.Erros]);
        }

        var cartaoDoUsuario = await cartoes.ObterDoUsuarioAsync(comando.UsuarioId, cancellationToken);
        if (cartaoDoUsuario is null)
        {
            return Resultado.Falha<DetalheFatura>(ErrosCartao.NaoEncontrado);
        }

        var carteiraDoUsuario = await contas.ObterCarteiraDoUsuarioAsync(comando.UsuarioId, cancellationToken);
        if (carteiraDoUsuario is null)
        {
            return Resultado.Falha<DetalheFatura>(ErrosIdentidade.UsuarioNaoEncontrado);
        }

        var existente = await faturas.ObterPagaPorChaveAsync(cartaoDoUsuario.Id, chave.Valor, cancellationToken);
        if (existente is not null)
        {
            return await ResolverExistenteAsync(existente);
        }

        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cartao = await cartoes.BloquearAsync(cartaoDoUsuario.Id, cancellationToken)
                ?? throw new InvalidOperationException("O cartão não foi encontrado para bloqueio.");
            existente = await faturas.ObterPagaPorChaveAsync(cartao.Id, chave.Valor, cancellationToken);
            if (existente is not null)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return await ResolverExistenteAsync(existente);
            }

            var agora = relogio.AgoraEmMicrossegundos();
            var hoje = calendario.Hoje(agora).Data;
            var fatura = await faturas.ObterAsync(cartao.Id, competencia.Valor, sequencia.Valor, cancellationToken);
            if (fatura is null)
            {
                // O ciclo atual sem compras existe (aberto), mas não tem o que pagar.
                return await FalharAsync(sequencia.Valor == 1 && competencia.Valor == CompetenciaFatura.De(hoje) ? ErrosFatura.NaoDisponivel : ErrosFatura.NaoEncontrada);
            }

            // Só o adiantamento depende de não haver fatura vencida (FR-016a); a consulta fica sob o bloqueio do cartão.
            var adiantamento = fatura.Situacao(hoje) == SituacaoFatura.Aberta;
            var existeVencida = adiantamento && await faturas.ExisteVencidaAsync(cartao.Id, hoje, cancellationToken);
            var configuracao = opcoes.CurrentValue;
            var pagamento = fatura.Pagar(
                hoje, configuracao.JurosAtrasoMensalPercentual, chave.Valor, agora, existeVencida, comando.Valor, configuracao.PagamentoMinimoPercentual);
            if (!pagamento.Sucesso)
            {
                if (pagamento.Erros[0] == ErrosFatura.VencidaPendente)
                {
                    LogAdiantamentoRecusado(logger, fatura.Id.Valor, cartao.Id.Valor);
                }

                return await FalharAsync(pagamento.Erros[0]);
            }

            // Débito pelo contrato de Contas, no mesmo ponto do bloqueio de antes (specs/019-modulo-contas, research R6).
            if (!(await movimentacao.DebitarAsync(fatura.DebitoDoPagamento(carteiraDoUsuario.CarteiraId, agora), cancellationToken)).Sucesso)
            {
                return await FalharAsync(ErrosFatura.SaldoInsuficiente);
            }

            // O restante, com os juros do mês, na fatura não paga da competência seguinte ou do ciclo de hoje (FR-004, FR-005).
            if (pagamento.Valor.Parcial)
            {
                var destino = await faturas.ObterOuAbrirNaoPagaAsync(cartao.Id, fatura.CompetenciaDoRestante(hoje), agora, cancellationToken);
                foreach (var lancamento in fatura.LancarRestante(destino, configuracao.JurosSaldoAnteriorMensalPercentual, hoje, agora))
                {
                    faturas.Adicionar(lancamento);
                }
            }

            // No adiantamento a fatura fecha agora: o crédito de estorno usado libera limite (specs/027-pagamento-parcial-estorno, R3, R4).
            if (adiantamento)
            {
                await apuracao.ApurarAsync(cartao, fatura, agora, cancellationToken);
            }

            // O limite é da bandeira (specs/025-bandeira-externa, R7): cartão ativo avisa pelo outbox; cartão antigo ainda
            // pendente abate o consumo guardado para o primeiro registro (data-model §1). Nunca chama a bandeira aqui.
            // Só o principal libera limite; o evento vai mesmo com zero, para tirar a inadimplência (FR-006, FR-007).
            if (cartao.Estado == EstadoCartao.Ativo)
            {
                saida.Adicionar(FaturaPagaV1.Criar(cartao, fatura, pagamento.Valor.ValorLiberado, agora));
            }
            else if (await cartoes.ObterRegistroInicialAsync(cartao.Id, cancellationToken) is { LimiteUtilizado: > 0 } registro)
            {
                registro.Abater(Math.Min(pagamento.Valor.ValorLiberado, registro.LimiteUtilizado));
            }

            if (await unidade.ConfirmarAsync(cancellationToken) == ResultadoGravacaoCartoes.ChaveDuplicada)
            {
                existente = await faturas.ObterPagaPorChaveAsync(cartao.Id, chave.Valor, cancellationToken);
                return existente is null
                    ? throw new InvalidOperationException("Chave de idempotência duplicada sem fatura correspondente.")
                    : await ResolverExistenteAsync(existente);
            }

            metricas.RegistrarFaturaPaga(pagamento.Valor.DiasAtraso > 0, adiantamento, pagamento.Valor.Parcial);
            LogPaga(logger, fatura.Id.Valor, cartao.Id.Valor, pagamento.Valor.ValorPago, pagamento.Valor.ValorLiberado, pagamento.Valor.DiasAtraso, adiantamento);
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }

        return await obterFatura.DetalharAsync(cartaoDoUsuario.Id, competencia.Valor, cancellationToken, sequencia.Valor);

        // A mesma chave só devolve o original se for a mesma fatura e o mesmo valor (sem valor = o total; R1).
        async Task<Resultado<DetalheFatura>> ResolverExistenteAsync(FaturaPagaPorChave paga) =>
            paga.Competencia == competencia.Valor && paga.Sequencia == sequencia.Valor
                && (comando.Valor is { } valor ? valor == paga.ValorPago : !paga.Parcial)
                ? await obterFatura.DetalharAsync(cartaoDoUsuario.Id, paga.Competencia, cancellationToken, paga.Sequencia)
                : Resultado.Falha<DetalheFatura>(ErrosIdempotencia.Divergente);

        async Task<Resultado<DetalheFatura>> FalharAsync(Erro erro)
        {
            await unidade.DesfazerAsync(cancellationToken);
            return Resultado.Falha<DetalheFatura>(erro);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Fatura {FaturaId} do cartão {CartaoId} paga: valor {Valor}, liberado {ValorLiberado}, {DiasAtraso} dia(s) de atraso, adiantada {Adiantada}")]
    private static partial void LogPaga(ILogger logger, Guid faturaId, Guid cartaoId, decimal valor, decimal valorLiberado, int diasAtraso, bool adiantada);

    [LoggerMessage(Level = LogLevel.Information, Message = "Adiantamento da fatura {FaturaId} do cartão {CartaoId} recusado: há fatura vencida sem pagamento")]
    private static partial void LogAdiantamentoRecusado(ILogger logger, Guid faturaId, Guid cartaoId);
}
