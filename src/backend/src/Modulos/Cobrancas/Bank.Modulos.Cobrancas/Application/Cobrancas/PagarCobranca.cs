using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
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
internal sealed class PagarCobranca(
    ICobrancaRepositorio cobrancas,
    ICobrancaConsultas consultas,
    IPagamentosCartoes pagamentos,
    IConsultasIdentidade usuarios,
    IUnidadeDeCobrancas unidade,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    ILogger<PagarCobranca> logger)
{
    private readonly ExecucaoPagamentoCobranca _execucao = new(cobrancas, usuarios, unidade, logger);

    public async Task<Resultado<CobrancaPagaComCartao>> ExecutarAsync(PagarCobrancaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var dia = calendario.Hoje(relogio.GetUtcNow()).Data;
        var validacao = await ValidarAsync(comando, cancellationToken);
        if (!validacao.Sucesso)
        {
            return Resultado.Falha<CobrancaPagaComCartao>(validacao.Erros);
        }

        var entrada = validacao.Valor;
        var pagador = comando.PagadorUsuarioId;

        return await _execucao.ExecutarAsync(
            new PassosPagamentoCobranca(
                pagador,
                dia,
                entrada.CobrancaId,
                entrada.Parcelas,
                // Direcionada: terceiros não a veem (404) e a destinatária a aprova pelo cartão dela (409;
                // specs/028-notificacoes-clientes, FR-030, FR-032; R6).
                cobranca => !cobranca.PodeSerVistaPor(pagador) ? ErrosCobranca.NaoEncontrada
                    : cobranca.Direcionada ? ErrosCobranca.Direcionada
                    : null,
                ct => pagamentos.ObterAprovadoPorChaveAsync(pagador, entrada.Chave, entrada.Dados, ct),
                (cobranca, lojistaNome, ct) => pagamentos.AutorizarAsync(
                    new PedidoAutorizacao(
                        pagador, entrada.Dados, ReferenciaCobranca.De(cobranca.Id.Valor), cobranca.Valor, cobranca.Descricao,
                        lojistaNome, entrada.Chave, entrada.Parcelas),
                    ct)),
            cancellationToken);
    }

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
}
