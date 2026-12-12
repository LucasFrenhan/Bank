using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cartoes.Application.BandeiraExterna;

/// <summary>Tradução dos códigos de recusa da bandeira para os motivos do Bank (specs/025-bandeira-externa, R9; FR-022).</summary>
internal static class TraducaoMotivos
{
    /// <summary>O motivo; um código desconhecido vira <see cref="MotivoRecusa.RecusadaPelaBandeira"/>.</summary>
    public static MotivoRecusa De(string codigo) => codigo switch
    {
        "cartao-nao-registrado" => MotivoRecusa.CartaoNaoAutorizado,
        "inadimplencia" => MotivoRecusa.FaturaVencida,
        "limite-insuficiente" => MotivoRecusa.LimiteInsuficiente,
        "cartao-bloqueado" => MotivoRecusa.CartaoBloqueado,
        _ => MotivoRecusa.RecusadaPelaBandeira,
    };
}

/// <summary>A bandeira não respondeu: a mensageria repete conforme a assinatura e, no fim, manda para a DLQ (R7).</summary>
internal sealed class BandeiraIndisponivelException : Exception
{
    public BandeiraIndisponivelException()
    {
    }

    public BandeiraIndisponivelException(string message)
        : base(message)
    {
    }

    public BandeiraIndisponivelException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Uma compra aprovada e gravada (<c>cartoes.compra-registrada</c>).</summary>
internal sealed record CompraRegistrada(CartaoId CartaoId, AutorizacaoBandeiraId AutorizacaoBandeiraId);

/// <summary>Uma fatura paga (<c>cartoes.fatura-paga</c>).</summary>
internal sealed record FaturaPagaNoBank(CartaoId CartaoId, CartaoBandeiraId CartaoBandeiraId, FaturaId FaturaId, decimal ValorLiberado);

/// <summary>Uma fatura vencida e não paga (<c>cartoes.fatura-vencida</c>).</summary>
internal sealed record FaturaVencidaNoBank(CartaoId CartaoId, CartaoBandeiraId CartaoBandeiraId, FaturaId FaturaId);

/// <summary>Um estorno pedido pelo cobrador (<c>cartoes.estorno-solicitado</c>).</summary>
internal sealed record EstornoSolicitadoNoBank(EstornoId EstornoId, AutorizacaoBandeiraId AutorizacaoBandeiraId);

/// <summary>Limite a liberar por abatimento ou crédito usado (<c>cartoes.limite-liberado</c>).</summary>
internal sealed record LimiteLiberadoNoBank(CartaoId CartaoId, CartaoBandeiraId CartaoBandeiraId, Guid LiberacaoId, decimal Valor);

/// <summary>
/// Efeitos dos avisos à bandeira, chamados pelos manipuladores do Worker (specs/025-bandeira-externa, R7; FR-008, FR-020,
/// FR-024, FR-025): chamam a bandeira (idempotente pela chave) e, com a resposta, atualizam a cópia do limite com o
/// cartão bloqueado (só versão maior, R8). Sem resposta válida, lançam exceção para a nova tentativa da mensageria.
/// Rodam na unidade de trabalho que a mensageria abriu para a entrega.
/// </summary>
internal sealed partial class AvisosBandeira(
    IBandeira bandeira, ICartaoRepositorio cartoes, IEstornoRepositorio estornos, TimeProvider relogio, ILogger<AvisosBandeira> logger)
{
    /// <summary>
    /// Envia o estorno à bandeira e grava o id dela e o envio, com o cartão bloqueado (specs/027-pagamento-parcial-estorno,
    /// R7). A reserva ainda não confirmada e a bandeira fora do ar seguem a nova tentativa; a autorização desconhecida vai
    /// para a DLQ. Se o estorno já foi decidido (aviso processado antes), só confere o id.
    /// </summary>
    public async Task SolicitarEstornoAsync(EstornoSolicitadoNoBank pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        switch (await bandeira.SolicitarEstornoAsync(pedido.AutorizacaoBandeiraId, pedido.EstornoId, cancellationToken))
        {
            case EstornoAceitoNaBandeira aceito:
                var estorno = await estornos.ObterAsync(pedido.EstornoId, cancellationToken)
                    ?? throw new InvalidOperationException($"Estorno {pedido.EstornoId} não encontrado.");
                _ = await cartoes.BloquearAsync(estorno.CartaoId, cancellationToken)
                    ?? throw new InvalidOperationException($"Cartão {estorno.CartaoId} não encontrado.");
                var envio = estorno.MarcarEnviado(aceito.EstornoBandeiraId, relogio.AgoraEmMicrossegundos());
                if (!envio.Sucesso)
                {
                    LogEnvioIgnorado(logger, pedido.EstornoId.Valor, envio.Erros[0].Codigo);
                }

                break;
            case EstornoRecusadoPelaBandeira recusado:
                LogEstornoRecusado(logger, pedido.EstornoId.Valor, recusado.Codigo);
                throw new InvalidOperationException($"A bandeira recusou o pedido do estorno {pedido.EstornoId}: {recusado.Codigo}.");
            case BandeiraIndisponivel indisponivel:
                throw new BandeiraIndisponivelException($"Pedido do estorno {pedido.EstornoId}: {indisponivel.Causa}.");
            default:
                throw new InvalidOperationException("Resposta inesperada da bandeira no pedido de estorno.");
        }
    }

    /// <summary>Libera limite na bandeira (R4); a recusa por dado divergente vai para a DLQ, como no pagamento de fatura.</summary>
    public async Task LiberarLimiteAsync(LimiteLiberadoNoBank liberacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(liberacao);
        switch (await bandeira.LiberarLimiteAsync(liberacao.CartaoBandeiraId, liberacao.LiberacaoId, liberacao.Valor, cancellationToken))
        {
            case LimiteLiberadoNaBandeira liberado:
                await AtualizarCopiaAsync(liberacao.CartaoId, liberado.Limite, cancellationToken);
                break;
            case LiberacaoRecusadaPelaBandeira recusada:
                LogLiberacaoLimiteRecusada(logger, liberacao.LiberacaoId, liberacao.CartaoId.Valor, recusada.Codigo);
                throw new InvalidOperationException($"A bandeira recusou a liberação {liberacao.LiberacaoId}: {recusada.Codigo}.");
            case BandeiraIndisponivel indisponivel:
                throw new BandeiraIndisponivelException($"Liberação {liberacao.LiberacaoId}: {indisponivel.Causa}.");
            default:
                throw new InvalidOperationException("Resposta inesperada da bandeira na liberação de limite.");
        }
    }

    public async Task ConfirmarCompraAsync(CompraRegistrada compra, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(compra);
        switch (await bandeira.ConfirmarAsync(compra.AutorizacaoBandeiraId, cancellationToken))
        {
            case ReservaConfirmadaNaBandeira confirmada:
                if (confirmada.Tardia)
                {
                    LogConfirmacaoTardia(logger, compra.AutorizacaoBandeiraId.Valor);
                }

                await AtualizarCopiaAsync(compra.CartaoId, confirmada.Limite, cancellationToken);
                break;
            case BandeiraIndisponivel indisponivel:
                throw new BandeiraIndisponivelException($"Confirmação da autorização {compra.AutorizacaoBandeiraId}: {indisponivel.Causa}.");
            default:
                throw new InvalidOperationException("Resposta inesperada da bandeira na confirmação.");
        }
    }

    public async Task InformarPagamentoFaturaAsync(FaturaPagaNoBank fatura, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fatura);
        switch (await bandeira.InformarPagamentoFaturaAsync(fatura.CartaoBandeiraId, fatura.FaturaId, fatura.ValorLiberado, cancellationToken))
        {
            case AvisoAplicadoNaBandeira aplicado:
                await AtualizarCopiaAsync(fatura.CartaoId, aplicado.Limite, cancellationToken);
                break;
            case LiberacaoRecusadaPelaBandeira recusada:
                // Dado divergente entre Bank e bandeira: segue a nova tentativa e termina na DLQ, para diagnóstico.
                LogLiberacaoRecusada(logger, fatura.FaturaId.Valor, fatura.CartaoId.Valor, recusada.Codigo);
                throw new InvalidOperationException($"A bandeira recusou a liberação da fatura {fatura.FaturaId}: {recusada.Codigo}.");
            case BandeiraIndisponivel indisponivel:
                throw new BandeiraIndisponivelException($"Pagamento da fatura {fatura.FaturaId}: {indisponivel.Causa}.");
            default:
                throw new InvalidOperationException("Resposta inesperada da bandeira no pagamento de fatura.");
        }
    }

    public async Task InformarInadimplenciaAsync(FaturaVencidaNoBank fatura, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fatura);
        switch (await bandeira.InformarInadimplenciaAsync(fatura.CartaoBandeiraId, fatura.FaturaId, cancellationToken))
        {
            case AvisoAplicadoNaBandeira aplicado:
                await AtualizarCopiaAsync(fatura.CartaoId, aplicado.Limite, cancellationToken);
                break;
            case BandeiraIndisponivel indisponivel:
                throw new BandeiraIndisponivelException($"Inadimplência da fatura {fatura.FaturaId}: {indisponivel.Causa}.");
            default:
                throw new InvalidOperationException("Resposta inesperada da bandeira na inadimplência.");
        }
    }

    /// <summary>Com o cartão bloqueado: a API pode estar atualizando a mesma cópia numa autorização.</summary>
    private async Task AtualizarCopiaAsync(CartaoId cartaoId, LimiteInformado limite, CancellationToken cancellationToken)
    {
        var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken)
            ?? throw new InvalidOperationException($"Cartão {cartaoId} não encontrado.");
        cartao.AtualizarLimite(limite);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Envio do estorno {EstornoId} à bandeira sem efeito: {Codigo}")]
    private static partial void LogEnvioIgnorado(ILogger logger, Guid estornoId, string codigo);

    [LoggerMessage(Level = LogLevel.Error, Message = "A bandeira recusou o pedido do estorno {EstornoId}: {Codigo}")]
    private static partial void LogEstornoRecusado(ILogger logger, Guid estornoId, string codigo);

    [LoggerMessage(Level = LogLevel.Error, Message = "A bandeira recusou a liberação {LiberacaoId} do cartão {CartaoId}: {Codigo}")]
    private static partial void LogLiberacaoLimiteRecusada(ILogger logger, Guid liberacaoId, Guid cartaoId, string codigo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Autorização {AutorizacaoBandeiraId} confirmada depois de expirar a reserva (confirmação tardia)")]
    private static partial void LogConfirmacaoTardia(ILogger logger, Guid autorizacaoBandeiraId);

    [LoggerMessage(Level = LogLevel.Error, Message = "A bandeira recusou a liberação da fatura {FaturaId} do cartão {CartaoId}: {Codigo}")]
    private static partial void LogLiberacaoRecusada(ILogger logger, Guid faturaId, Guid cartaoId, string codigo);
}
