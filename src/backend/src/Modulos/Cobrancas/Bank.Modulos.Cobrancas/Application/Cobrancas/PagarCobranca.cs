using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

/// <summary>Pedido de pagamento; o texto do registro não mostra os dados do cartão (research R2).</summary>
internal sealed record PagarCobrancaComando(
    UsuarioId PagadorUsuarioId,
    string? CobrancaId,
    string? ChaveIdempotencia,
    string? NomeTitularCartao,
    string? NumeroCartao,
    string? Validade,
    string? Cvv,
    int? Parcelas = null)
{
    public override string ToString() => $"{nameof(PagarCobrancaComando)} {{ {nameof(CobrancaId)} = {CobrancaId} }}";
}

/// <param name="Replay">Reenvio idempotente: resultado original, sem novo consumo de limite.</param>
internal sealed record CobrancaPagaComCartao(PagamentoAprovado Pagamento, bool Replay);

/// <summary>
/// Pagamento de cobrança com o cartão One Bank do próprio pagador (specs/014-cartao-credito-cobrancas, US3;
/// FR-014 a FR-021): validação, idempotência (research R10), bloqueio cobrança → cartão (R8), decisão da
/// bandeira (R11) e gravação atômica. Nenhum saldo muda. Cartões é usado só pelo contrato público
/// (specs/021-modulo-cartoes, FR-006, FR-009; research R7), que também valida e lança as parcelas
/// (specs/026-parcelamento-compras, R7).
/// </summary>
internal sealed partial class PagarCobranca(
    ICobrancaRepositorio cobrancas,
    ICobrancaConsultas consultas,
    IPagamentosCartoes pagamentos,
    IConsultasIdentidade usuarios,
    IUnidadeDeCobrancas unidade,
    ILogger<PagarCobranca> logger)
{
    public async Task<Resultado<CobrancaPagaComCartao>> ExecutarAsync(PagarCobrancaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var validacao = await ValidarAsync(comando, cancellationToken);
        if (!validacao.Sucesso)
        {
            return Resultado.Falha<CobrancaPagaComCartao>(validacao.Erros);
        }

        var entrada = validacao.Valor;
        var pagador = comando.PagadorUsuarioId;

        var existente = await pagamentos.ObterAprovadoPorChaveAsync(pagador, entrada.Chave, entrada.Dados, cancellationToken);
        if (existente is not null)
        {
            return ResolverExistente(existente, entrada);
        }

        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cobranca = await cobrancas.BloquearAsync(entrada.CobrancaId, cancellationToken);
            // Direcionada: terceiros não a veem (404) e a destinatária a aprova pelo cartão dela (409;
            // specs/028-notificacoes-clientes, FR-030, FR-032; R6).
            if (cobranca is null || !cobranca.PodeSerVistaPor(pagador))
            {
                await unidade.DesfazerAsync(cancellationToken);
                return Resultado.Falha<CobrancaPagaComCartao>(ErrosCobranca.NaoEncontrada);
            }

            if (cobranca.Direcionada)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return Resultado.Falha<CobrancaPagaComCartao>(ErrosCobranca.Direcionada);
            }

            // Requisições simultâneas com a mesma cobrança esperam no bloqueio; com a mesma chave e cobranças
            // diferentes, encontram-se no índice do pagamento aprovado na confirmação (specs/021, research R5).
            existente = await pagamentos.ObterAprovadoPorChaveAsync(pagador, entrada.Chave, entrada.Dados, cancellationToken);
            if (existente is not null)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return ResolverExistente(existente, entrada);
            }

            if (cobranca.Status != StatusCobranca.Pendente)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return Resultado.Falha<CobrancaPagaComCartao>(ErrosCobranca.NaoPendente);
            }

            // O nome do lojista vai na compra como estabelecimento (specs/021, research R7).
            var lojista = await usuarios.ObterTitularAsync(cobranca.LojistaUsuarioId, cancellationToken)
                ?? throw new InvalidOperationException("O lojista da cobrança não foi encontrado.");

            var decisao = await pagamentos.AutorizarAsync(
                new PedidoAutorizacao(
                    pagador, entrada.Dados, ReferenciaCobranca.De(cobranca.Id.Valor), cobranca.Valor, cobranca.Descricao,
                    lojista.NomeCompleto, entrada.Chave, entrada.Parcelas),
                cancellationToken);

            if (decisao.Resultado == ResultadoDecisao.Recusada)
            {
                var motivo = decisao.Motivo!.Value;
                cobranca.RegistrarRecusa(motivo, decisao.Em);
                await unidade.ConfirmarAsync(cancellationToken);

                LogRecusada(logger, cobranca.Id.Valor, motivo);
                return Resultado.Falha<CobrancaPagaComCartao>(ErrosCartoes.De(motivo));
            }

            var execucao = PagamentoCobranca.Executar(cobranca, pagador, decisao, lojista.NomeCompleto);
            if (!execucao.Sucesso)
            {
                throw new InvalidOperationException("A bandeira aprovou um pagamento que o domínio recusou.");
            }

            cobrancas.Adicionar(execucao.Valor);
            if (await unidade.ConfirmarAsync(cancellationToken) == ResultadoGravacao.ChaveDuplicada)
            {
                existente = await pagamentos.ObterAprovadoPorChaveAsync(pagador, entrada.Chave, entrada.Dados, cancellationToken);
                return existente is null
                    ? throw new InvalidOperationException("Chave de idempotência duplicada sem pagamento correspondente.")
                    : ResolverExistente(existente, entrada);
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
    private static Resultado<CobrancaPagaComCartao> ResolverExistente(PagamentoAprovadoCartao existente, Entrada entrada) =>
        existente.Cobranca.Valor == entrada.CobrancaId.Valor && existente.DadosConferem && existente.Parcelas == entrada.Parcelas
            ? Resultado.Ok(new CobrancaPagaComCartao(
                new PagamentoAprovado(
                    CobrancaId.De(existente.Cobranca.Valor), existente.Valor, existente.CodigoBandeira, existente.UltimosDigitos,
                    existente.CodigoAutorizacao, existente.Estabelecimento, existente.Em, existente.Parcelas, existente.Total),
                Replay: true))
            : Resultado.Falha<CobrancaPagaComCartao>(ErrosIdempotencia.Divergente);

    /// <summary>
    /// Acumula os erros de todos os campos (FR-015): chave e identificador, os dados do cartão e, com a cobrança encontrada,
    /// as parcelas para o valor dela, sem consultar a bandeira (specs/026-parcelamento-compras, FR-005).
    /// </summary>
    private async Task<Resultado<Entrada>> ValidarAsync(PagarCobrancaComando comando, CancellationToken cancellationToken)
    {
        var chave = Entradas.LerChaveIdempotencia(comando.ChaveIdempotencia);
        var id = Entradas.LerIdentificador(comando.CobrancaId, ConsultarCobranca.CampoIdentificador);
        var dados = pagamentos.ValidarDados(comando.NomeTitularCartao, comando.NumeroCartao, comando.Validade, comando.Cvv);

        List<Erro> erros = [.. chave.Erros, .. id.Erros, .. dados.Erros];
        var parcelas = comando.Parcelas ?? 1;
        if (id.Sucesso && await consultas.ObterAsync(CobrancaId.De(id.Valor), cancellationToken) is { } cobranca && cobranca.PodeSerVistaPor(comando.PagadorUsuarioId))
        {
            var validacao = pagamentos.ValidarParcelas(cobranca.Valor, comando.Parcelas);
            erros.AddRange(validacao.Erros);
            parcelas = validacao.Sucesso ? validacao.Valor : parcelas;
        }

        return erros.Count > 0
            ? Resultado.Falha<Entrada>(erros)
            : Resultado.Ok(new Entrada(chave.Valor, CobrancaId.De(id.Valor), dados.Valor, parcelas));
    }

    private sealed record Entrada(Guid Chave, CobrancaId CobrancaId, DadosCartaoInformados Dados, int Parcelas);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cobrança {CobrancaId} paga com o cartão {CartaoId}: valor {Valor} em {Parcelas} parcela(s)")]
    private static partial void LogAprovada(ILogger logger, Guid cobrancaId, Guid cartaoId, decimal valor, int parcelas);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pagamento da cobrança {CobrancaId} recusado pela bandeira: {Motivo}")]
    private static partial void LogRecusada(ILogger logger, Guid cobrancaId, MotivoRecusa motivo);
}
