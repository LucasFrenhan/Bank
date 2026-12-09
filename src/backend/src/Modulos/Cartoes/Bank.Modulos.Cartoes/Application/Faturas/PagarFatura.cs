using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos;
using Bank.Modulos.Cartoes.Application.Cartoes;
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

internal sealed record PagarFaturaComando(UsuarioId UsuarioId, string? Competencia, string? ChaveIdempotencia);

/// <summary>
/// Pagamento total da fatura com o saldo da carteira (specs/014-cartao-credito-cobrancas, US5; FR-028, FR-028a):
/// bloqueio cartão → carteira, juros do dia, débito (contrato de Contas), lançamento e o aviso à bandeira (evento <c>cartoes.fatura-paga</c>, specs/025-bandeira-externa) numa transação.
/// </summary>
internal sealed partial class PagarFatura(
    ICartaoRepositorio cartoes,
    IFaturaRepositorio faturas,
    IConsultasContas contas,
    IMovimentacaoContas movimentacao,
    IUnidadeDeCartoes unidade,
    ISaidaDeEventos saida,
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
        if (!chave.Sucesso || !competencia.Sucesso)
        {
            return Resultado.Falha<DetalheFatura>([.. chave.Erros, .. competencia.Erros]);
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

        var existente = await faturas.ObterCompetenciaPorChaveAsync(cartaoDoUsuario.Id, chave.Valor, cancellationToken);
        if (existente is not null)
        {
            return await ResolverExistenteAsync(existente.Value);
        }

        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cartao = await cartoes.BloquearAsync(cartaoDoUsuario.Id, cancellationToken)
                ?? throw new InvalidOperationException("O cartão não foi encontrado para bloqueio.");
            existente = await faturas.ObterCompetenciaPorChaveAsync(cartao.Id, chave.Valor, cancellationToken);
            if (existente is not null)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return await ResolverExistenteAsync(existente.Value);
            }

            var agora = relogio.AgoraEmMicrossegundos();
            var hoje = calendario.Hoje(agora).Data;
            var fatura = await faturas.ObterAsync(cartao.Id, competencia.Valor, 1, cancellationToken);
            if (fatura is null)
            {
                // O ciclo atual sem compras existe (aberto), mas não tem o que pagar.
                return await FalharAsync(competencia.Valor == CompetenciaFatura.De(hoje) ? ErrosFatura.NaoDisponivel : ErrosFatura.NaoEncontrada);
            }

            var pagamento = fatura.Pagar(hoje, opcoes.CurrentValue.JurosAtrasoMensalPercentual, chave.Valor, agora);
            if (!pagamento.Sucesso)
            {
                return await FalharAsync(pagamento.Erros[0]);
            }

            // Débito pelo contrato de Contas, no mesmo ponto do bloqueio de antes (specs/019-modulo-contas, research R6).
            if (!(await movimentacao.DebitarAsync(fatura.DebitoDoPagamento(carteiraDoUsuario.CarteiraId, agora), cancellationToken)).Sucesso)
            {
                return await FalharAsync(ErrosFatura.SaldoInsuficiente);
            }

            // O limite é da bandeira (specs/025-bandeira-externa, R7): cartão ativo avisa pelo outbox; cartão antigo ainda
            // pendente abate o consumo guardado para o primeiro registro (data-model §1). Nunca chama a bandeira aqui.
            if (cartao.Estado == EstadoCartao.Ativo)
            {
                if (pagamento.Valor.Total > 0)
                {
                    saida.Adicionar(FaturaPagaV1.Criar(cartao, fatura, pagamento.Valor.Total, agora));
                }
            }
            else if (await cartoes.ObterRegistroInicialAsync(cartao.Id, cancellationToken) is { LimiteUtilizado: > 0 } registro)
            {
                registro.Abater(Math.Min(pagamento.Valor.Total, registro.LimiteUtilizado));
            }

            if (await unidade.ConfirmarAsync(cancellationToken) == ResultadoGravacaoCartoes.ChaveDuplicada)
            {
                existente = await faturas.ObterCompetenciaPorChaveAsync(cartao.Id, chave.Valor, cancellationToken);
                return existente is null
                    ? throw new InvalidOperationException("Chave de idempotência duplicada sem fatura correspondente.")
                    : await ResolverExistenteAsync(existente.Value);
            }

            metricas.RegistrarFaturaPaga(pagamento.Valor.DiasAtraso > 0);
            LogPaga(logger, fatura.Id.Valor, cartao.Id.Valor, pagamento.Valor.ValorAPagar, pagamento.Valor.DiasAtraso);
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }

        return await obterFatura.DetalharAsync(cartaoDoUsuario.Id, competencia.Valor, cancellationToken);

        async Task<Resultado<DetalheFatura>> ResolverExistenteAsync(CompetenciaFatura paga) =>
            paga == competencia.Valor
                ? await obterFatura.DetalharAsync(cartaoDoUsuario.Id, paga, cancellationToken)
                : Resultado.Falha<DetalheFatura>(ErrosIdempotencia.Divergente);

        async Task<Resultado<DetalheFatura>> FalharAsync(Erro erro)
        {
            await unidade.DesfazerAsync(cancellationToken);
            return Resultado.Falha<DetalheFatura>(erro);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Fatura {FaturaId} do cartão {CartaoId} paga: valor {Valor}, {DiasAtraso} dia(s) de atraso")]
    private static partial void LogPaga(ILogger logger, Guid faturaId, Guid cartaoId, decimal valor, int diasAtraso);
}
