using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Estornos;

internal sealed record SolicitarEstornoComando(UsuarioId LojistaUsuarioId, string? CobrancaId, string? ChaveIdempotencia);

/// <summary>
/// Pedido de estorno pelo cobrador (specs/027-pagamento-parcial-estorno, US2; FR-009 a FR-011; research R5, R8): bloqueia
/// a cobrança e o recebível, pede o estorno a Cartões (que bloqueia o cartão) e, por último, suspende o recebível
/// pendente ou debita da carteira o que o cobrador já recebeu, tudo numa transação. Sem saldo para o débito, nada fica.
/// </summary>
internal sealed partial class SolicitarEstorno(
    ICobrancaRepositorio cobrancas,
    IRecebivelRepositorio recebiveis,
    ICobrancaConsultas consultas,
    IEstornosCartoes estornos,
    IMovimentacaoContas movimentacao,
    IConsultasCartoes catalogo,
    InformacoesEstorno informacoes,
    IUnidadeDeCobrancas unidade,
    TimeProvider relogio,
    MetricasCobrancas metricas,
    ILogger<SolicitarEstorno> logger)
{
    /// <summary>Mesmo código do erro de Contas, com a mensagem do estorno.</summary>
    public static readonly Erro SaldoInsuficiente =
        new(ErrosContas.SaldoInsuficiente.Codigo, "O saldo da carteira não cobre o valor já recebido por esta cobrança.", TipoErro.RegraDeNegocio);

    public async Task<Resultado<DetalheCobranca>> ExecutarAsync(SolicitarEstornoComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var chave = Entradas.LerChaveIdempotencia(comando.ChaveIdempotencia);
        var identificador = Entradas.LerIdentificador(comando.CobrancaId, ConsultarCobranca.CampoIdentificador);
        if (!chave.Sucesso || !identificador.Sucesso)
        {
            return Resultado.Falha<DetalheCobranca>([.. chave.Erros, .. identificador.Erros]);
        }

        var id = CobrancaId.De(identificador.Valor);
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cobranca = await cobrancas.BloquearAsync(id, cancellationToken);
            if (cobranca is null || cobranca.LojistaUsuarioId != comando.LojistaUsuarioId)
            {
                return await FalharAsync(ErrosCobranca.NaoEncontrada);
            }

            var bloqueado = await recebiveis.BloquearDaCobrancaAsync(id, cancellationToken);
            var pedido = await estornos.SolicitarAsync(ReferenciaCobranca.De(id.Valor), chave.Valor, cancellationToken);
            if (!pedido.Sucesso)
            {
                return await FalharAsync(pedido.Erros[0]);
            }

            if (pedido.Valor.Repetido)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return await DetalharAsync();
            }

            var recebivel = bloqueado?.Recebivel ?? throw new InvalidOperationException("A cobrança paga com cartão não tem recebível.");
            var agora = relogio.AgoraEmMicrossegundos();
            var estorno = pedido.Valor.Estorno.Id;
            if (recebivel.Situacao == SituacaoRecebivel.Pendente)
            {
                recebivel.Suspender(agora);
                recebiveis.Adicionar(EstornoCobranca.Suspensao(estorno, recebivel, agora));
            }
            else
            {
                var efeito = EstornoCobranca.Debito(estorno, recebivel, agora);
                if (!(await movimentacao.DebitarAsync(efeito.MovimentoDoDebito(recebivel.CarteiraId, bloqueado.DescricaoCobranca, agora), cancellationToken)).Sucesso)
                {
                    return await FalharAsync(SaldoInsuficiente);
                }

                recebiveis.Adicionar(efeito);
            }

            await unidade.ConfirmarAsync(cancellationToken);
            metricas.RegistrarEstornoSolicitado(recebivel.Situacao == SituacaoRecebivel.Pendente);
            LogSolicitado(logger, estorno.Valor, id.Valor, recebivel.Situacao);
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }

        return await DetalharAsync();

        async Task<Resultado<DetalheCobranca>> DetalharAsync()
        {
            var dados = await consultas.ObterAsync(id, cancellationToken)
                ?? throw new InvalidOperationException("A cobrança estornada não foi encontrada.");
            return Resultado.Ok(await informacoes.CompletarAsync(comando.LojistaUsuarioId, DetalheCobranca.Para(comando.LojistaUsuarioId, dados, catalogo), cancellationToken));
        }

        async Task<Resultado<DetalheCobranca>> FalharAsync(Erro erro)
        {
            await unidade.DesfazerAsync(cancellationToken);
            return Resultado.Falha<DetalheCobranca>(erro);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Estorno {EstornoId} pedido pelo cobrador na cobrança {CobrancaId}; recebível {Situacao}")]
    private static partial void LogSolicitado(ILogger logger, Guid estornoId, Guid cobrancaId, SituacaoRecebivel situacao);
}
