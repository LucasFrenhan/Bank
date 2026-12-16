using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

/// <summary>Aprovação da cobrança direcionada com o cartão da própria destinatária, sem dados digitados.</summary>
internal sealed record AprovarCobrancaComando(UsuarioId PagadorUsuarioId, string? CobrancaId, string? ChaveIdempotencia, int? Parcelas = null);

/// <summary>
/// Aprovação da cobrança direcionada (specs/028-notificacoes-clientes, US5; FR-031, FR-032; R7): só a destinatária, com o
/// cartão dela (<see cref="IPagamentosCartoes.AutorizarComCartaoDoTitularAsync"/>), pelo mesmo trecho do pagamento por
/// link (<see cref="ExecucaoPagamentoCobranca"/>): idempotência, bloqueio, recusa, <c>cobranca.paga</c> e gravação atômica.
/// Para qualquer outro usuário, e para a cobrança por link, a cobrança não existe. Vale o prazo no momento do pedido
/// (specs/030-cobrancas-recebidas, R3).
/// </summary>
internal sealed class AprovarCobranca(
    ICobrancaRepositorio cobrancas,
    ICobrancaConsultas consultas,
    IPagamentosCartoes pagamentos,
    IConsultasIdentidade usuarios,
    IUnidadeDeCobrancas unidade,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    ILogger<AprovarCobranca> logger)
{
    private readonly ExecucaoPagamentoCobranca _execucao = new(cobrancas, usuarios, unidade, logger);

    public async Task<Resultado<CobrancaPagaComCartao>> ExecutarAsync(AprovarCobrancaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var dia = calendario.Hoje(relogio.GetUtcNow()).Data;
        var validacao = await ValidarAsync(comando, cancellationToken);
        if (!validacao.Sucesso)
        {
            return Resultado.Falha<CobrancaPagaComCartao>(validacao.Erros);
        }

        var (chave, cobrancaId, parcelas) = validacao.Valor;
        var pagador = comando.PagadorUsuarioId;

        return await _execucao.ExecutarAsync(
            new PassosPagamentoCobranca(
                pagador,
                dia,
                cobrancaId,
                parcelas,
                cobranca => cobranca.DestinatarioUsuarioId == pagador ? null : ErrosCobranca.NaoEncontrada,
                ct => pagamentos.ObterAprovadoDoTitularPorChaveAsync(pagador, chave, ct),
                (cobranca, lojistaNome, ct) => pagamentos.AutorizarComCartaoDoTitularAsync(
                    new PedidoAutorizacaoTitular(
                        pagador, ReferenciaCobranca.De(cobranca.Id.Valor), cobranca.Valor, cobranca.Descricao, lojistaNome, chave, parcelas),
                    ct)),
            cancellationToken);
    }

    /// <summary>
    /// Acumula os erros da chave, do identificador e, com a cobrança direcionada à pagadora, das parcelas para o valor dela
    /// (specs/026-parcelamento-compras, FR-005), sem consultar a bandeira.
    /// </summary>
    private async Task<Resultado<(Guid Chave, CobrancaId CobrancaId, int Parcelas)>> ValidarAsync(AprovarCobrancaComando comando, CancellationToken cancellationToken)
    {
        var chave = Entradas.LerChaveIdempotencia(comando.ChaveIdempotencia);
        var id = Entradas.LerIdentificador(comando.CobrancaId, ConsultarCobranca.CampoIdentificador);

        List<Erro> erros = [.. chave.Erros, .. id.Erros];
        var parcelas = comando.Parcelas ?? 1;
        if (id.Sucesso && await consultas.ObterAsync(CobrancaId.De(id.Valor), cancellationToken) is { } cobranca
            && cobranca.DestinatarioUsuarioId == comando.PagadorUsuarioId)
        {
            var validacao = pagamentos.ValidarParcelas(cobranca.Valor, comando.Parcelas);
            erros.AddRange(validacao.Erros);
            parcelas = validacao.Sucesso ? validacao.Valor : parcelas;
        }

        return erros.Count > 0
            ? Resultado.Falha<(Guid, CobrancaId, int)>(erros)
            : Resultado.Ok((chave.Valor, CobrancaId.De(id.Valor), parcelas));
    }
}
