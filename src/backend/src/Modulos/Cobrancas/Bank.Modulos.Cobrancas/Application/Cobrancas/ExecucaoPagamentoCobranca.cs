using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

/// <summary>Pagamento validado, pronto para a execução comum.</summary>
/// <param name="Dia">Dia de Brasília do pedido, lido antes de esperar o bloqueio e a bandeira: é o que vale para o prazo (specs/030-cobrancas-recebidas, R3).</param>
/// <param name="Acesso">Regra de acesso de cada caminho, sobre a cobrança bloqueada: nulo permite.</param>
/// <param name="ObterExistenteAsync">Pagamento aprovado com a mesma chave, se houver.</param>
/// <param name="AutorizarAsync">Autorização em Cartões, com o nome do lojista como estabelecimento.</param>
internal sealed record PassosPagamentoCobranca(
    UsuarioId Pagador,
    DateOnly Dia,
    CobrancaId CobrancaId,
    int Parcelas,
    Func<Cobranca, Erro?> Acesso,
    Func<CancellationToken, Task<PagamentoAprovadoCartao?>> ObterExistenteAsync,
    Func<Cobranca, string, CancellationToken, Task<DecisaoBandeira>> AutorizarAsync);

/// <summary>
/// Trecho comum do pagamento por link e da aprovação da cobrança direcionada (specs/028-notificacoes-clientes, R7):
/// idempotência (specs/014, research R10), bloqueio da cobrança (R8), acesso, status, lojista, decisão de Cartões,
/// recusa gravada na cobrança, <see cref="PagamentoCobranca.Executar"/>, gravação atômica e duplicidade da chave.
/// </summary>
internal sealed partial class ExecucaoPagamentoCobranca(
    ICobrancaRepositorio cobrancas,
    IConsultasIdentidade usuarios,
    IUnidadeDeCobrancas unidade,
    ILogger logger)
{
    public async Task<Resultado<CobrancaPagaComCartao>> ExecutarAsync(PassosPagamentoCobranca passos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(passos);

        var existente = await passos.ObterExistenteAsync(cancellationToken);
        if (existente is not null)
        {
            return ResolverExistente(existente, passos);
        }

        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cobranca = await cobrancas.BloquearAsync(passos.CobrancaId, cancellationToken);
            var negado = cobranca is null ? ErrosCobranca.NaoEncontrada : passos.Acesso(cobranca);
            if (negado is not null)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return Resultado.Falha<CobrancaPagaComCartao>(negado);
            }

            // Requisições simultâneas com a mesma cobrança esperam no bloqueio; com a mesma chave e cobranças
            // diferentes, encontram-se no índice do pagamento aprovado na confirmação (specs/021, research R5).
            existente = await passos.ObterExistenteAsync(cancellationToken);
            if (existente is not null)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return ResolverExistente(existente, passos);
            }

            if (cobranca!.StatusEm(passos.Dia) != StatusCobranca.Pendente)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return Resultado.Falha<CobrancaPagaComCartao>(ErrosCobranca.NaoPendente);
            }

            // O nome do lojista vai na compra como estabelecimento (specs/021, research R7).
            var lojista = await usuarios.ObterTitularAsync(cobranca.LojistaUsuarioId, cancellationToken)
                ?? throw new InvalidOperationException("O lojista da cobrança não foi encontrado.");

            var decisao = await passos.AutorizarAsync(cobranca, lojista.NomeCompleto, cancellationToken);

            if (decisao.Resultado == ResultadoDecisao.Recusada)
            {
                var motivo = decisao.Motivo!.Value;
                cobranca.RegistrarRecusa(motivo, decisao.Em);
                await unidade.ConfirmarAsync(cancellationToken);

                LogRecusada(logger, cobranca.Id.Valor, motivo);
                return Resultado.Falha<CobrancaPagaComCartao>(ErrosCartoes.De(motivo));
            }

            var execucao = PagamentoCobranca.Executar(cobranca, passos.Pagador, decisao, lojista.NomeCompleto);
            if (!execucao.Sucesso)
            {
                throw new InvalidOperationException("A bandeira aprovou um pagamento que o domínio recusou.");
            }

            cobrancas.Adicionar(execucao.Valor);
            if (await unidade.ConfirmarAsync(cancellationToken) == ResultadoGravacao.ChaveDuplicada)
            {
                existente = await passos.ObterExistenteAsync(cancellationToken);
                return existente is null
                    ? throw new InvalidOperationException("Chave de idempotência duplicada sem pagamento correspondente.")
                    : ResolverExistente(existente, passos);
            }

            LogAprovada(logger, cobranca.Id.Valor, decisao.CartaoId!.Value, cobranca.Valor, decisao.Parcelas);

            return Resultado.Ok(new CobrancaPagaComCartao(
                new PagamentoAprovado(
                    cobranca.Id, cobranca.Valor, decisao.CodigoBandeira!, decisao.UltimosDigitos,
                    decisao.CodigoAutorizacao!, lojista.NomeCompleto, decisao.Em, decisao.Parcelas, decisao.Total),
                Replay: false));
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>Mesma chave: o mesmo resultado só para a mesma cobrança, os mesmos dados e a mesma quantidade de parcelas.</summary>
    private static Resultado<CobrancaPagaComCartao> ResolverExistente(PagamentoAprovadoCartao existente, PassosPagamentoCobranca passos) =>
        existente.Cobranca.Valor == passos.CobrancaId.Valor && existente.DadosConferem && existente.Parcelas == passos.Parcelas
            ? Resultado.Ok(new CobrancaPagaComCartao(
                new PagamentoAprovado(
                    CobrancaId.De(existente.Cobranca.Valor), existente.Valor, existente.CodigoBandeira, existente.UltimosDigitos,
                    existente.CodigoAutorizacao, existente.Estabelecimento, existente.Em, existente.Parcelas, existente.Total),
                Replay: true))
            : Resultado.Falha<CobrancaPagaComCartao>(ErrosIdempotencia.Divergente);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cobrança {CobrancaId} paga com o cartão {CartaoId}: valor {Valor} em {Parcelas} parcela(s)")]
    private static partial void LogAprovada(ILogger logger, Guid cobrancaId, Guid cartaoId, decimal valor, int parcelas);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pagamento da cobrança {CobrancaId} recusado pela bandeira: {Motivo}")]
    private static partial void LogRecusada(ILogger logger, Guid cobrancaId, MotivoRecusa motivo);
}
