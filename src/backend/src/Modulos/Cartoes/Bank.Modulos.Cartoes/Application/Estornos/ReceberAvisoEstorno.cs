using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cartoes.Application.Estornos;

/// <summary>O que fazer com o aviso depois do processamento.</summary>
internal enum DesfechoAvisoEstorno
{
    /// <summary>Gravado agora (aplicado, ignorado ou compra desconhecida): confirmar o recebimento.</summary>
    Processado,

    /// <summary>Já tinha sido gravado: só confirmar o recebimento.</summary>
    JaProcessado,

    /// <summary>Recusa de um estorno cujo envio ainda não foi gravado: não confirmar, a próxima busca traz de novo.</summary>
    Adiado,
}

/// <summary>
/// Um aviso de decisão de estorno da bandeira, na própria transação (specs/027-pagamento-parcial-estorno, FR-012, FR-015,
/// FR-019; research R5 a R7). Ordem dos bloqueios: cobrança e recebível (<see cref="IReacaoEstorno.PrepararAsync"/>) →
/// cartão → faturas → carteira (<see cref="IReacaoEstorno.ConcluirAsync"/>). O aviso é resolvido pela compra: a aprovação
/// conclui o estorno em andamento, aprova tardiamente o último expirado ou, sem nenhum, cria o estorno iniciado pela
/// bandeira; a recusa só vale para o estorno em andamento com o mesmo id na bandeira. A tabela <c>avisos_estorno</c> barra
/// a entrega repetida. Quem chama confirma o recebimento na bandeira só depois do commit.
/// </summary>
internal sealed partial class ReceberAvisoEstorno(
    ICartaoRepositorio cartoes,
    IFaturaRepositorio faturas,
    IEstornoRepositorio estornos,
    IReacaoEstorno reacao,
    LiberacaoDeLimite liberacao,
    IUnidadeDeCartoes unidade,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasCartoes metricas,
    ILogger<ReceberAvisoEstorno> logger)
{
    public const string MotivoPadrao = "Recusado pela bandeira";

    public async Task<DesfechoAvisoEstorno> ProcessarAsync(AvisoEstornoDaBandeira aviso, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        if (await estornos.AvisoProcessadoAsync(aviso.AvisoId, cancellationToken))
        {
            return DesfechoAvisoEstorno.JaProcessado;
        }

        var estornavel = await estornos.ObterCompraDaAutorizacaoAsync(aviso.AutorizacaoBandeiraId, cancellationToken);
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var agora = relogio.AgoraEmMicrossegundos();
            ResultadoAvisoEstorno resultado;
            if (estornavel is null)
            {
                LogCompraDesconhecida(logger, aviso.AvisoId.Valor, aviso.AutorizacaoBandeiraId.Valor);
                metricas.RegistrarEstornoDesconhecido();
                resultado = ResultadoAvisoEstorno.CompraDesconhecida;
            }
            else
            {
                var compra = estornavel.Compra;
                await reacao.PrepararAsync(compra.CobrancaId, cancellationToken);
                var cartao = await cartoes.BloquearAsync(compra.CartaoId, cancellationToken)
                    ?? throw new InvalidOperationException("O cartão da compra não foi encontrado para bloqueio.");
                if (await estornos.AvisoProcessadoAsync(aviso.AvisoId, cancellationToken))
                {
                    await unidade.DesfazerAsync(cancellationToken);
                    return DesfechoAvisoEstorno.JaProcessado;
                }

                var decisao = aviso.Tipo == AvisoEstornoDaBandeira.Aprovado
                    ? await AprovarAsync(aviso, compra, cartao, agora, cancellationToken)
                    : await RecusarAsync(aviso, compra, cancellationToken);
                if (decisao is null)
                {
                    await unidade.DesfazerAsync(cancellationToken);
                    LogAdiado(logger, aviso.AvisoId.Valor);
                    return DesfechoAvisoEstorno.Adiado;
                }

                resultado = decisao.Value;
            }

            estornos.Adicionar(AvisoEstorno.Registrar(aviso.AvisoId, aviso.Tipo, aviso.AutorizacaoBandeiraId, aviso.EstornoBandeiraId, resultado, agora));
            var gravacao = await unidade.ConfirmarAsync(cancellationToken);
            if (gravacao == ResultadoGravacaoCartoes.AvisoDuplicado)
            {
                return DesfechoAvisoEstorno.JaProcessado;
            }

            if (gravacao != ResultadoGravacaoCartoes.Ok)
            {
                // Nada foi gravado: sem confirmar o recebimento, o aviso volta na próxima busca.
                throw new InvalidOperationException($"O aviso de estorno não foi gravado: {gravacao}.");
            }

            LogProcessado(logger, aviso.AvisoId.Valor, aviso.Tipo, resultado);
            return DesfechoAvisoEstorno.Processado;
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task<ResultadoAvisoEstorno?> AprovarAsync(
        AvisoEstornoDaBandeira aviso, CompraCartao compra, Cartao cartao, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var ativo = await estornos.ObterAtivoAsync(compra.Id, cancellationToken);
        if (ativo is { Estado: SituacaoEstorno.Aprovado })
        {
            return ResultadoAvisoEstorno.Ignorado;
        }

        Estorno alvo;
        var tardia = false;
        if ((ativo ?? await estornos.ObterUltimoExpiradoAsync(compra.Id, cancellationToken)) is { } existente)
        {
            alvo = existente;
            // O id do aviso pode ser de um expirado anterior (aprovação tardia com outro em andamento): esse fica com ele.
            if (alvo.EstornoBandeiraId is null && !await estornos.IdDaBandeiraEmUsoAsync(aviso.EstornoBandeiraId, cancellationToken))
            {
                _ = alvo.MarcarEnviado(aviso.EstornoBandeiraId, agora);
            }

            var aprovacao = alvo.Aprovar(aviso.DecididoEm);
            if (!aprovacao.Sucesso || aprovacao.Valor.Repetida)
            {
                return ResultadoAvisoEstorno.Ignorado;
            }

            tardia = aprovacao.Valor.Tardia;
        }
        else
        {
            alvo = Estorno.PelaBandeira(compra, aviso.EstornoBandeiraId, aviso.DecididoEm, agora);
            estornos.Adicionar(alvo);
        }

        var hoje = calendario.Hoje(agora).Data;
        var parcelas = await faturas.ListarParcelasAsync(compra.Id, cancellationToken);
        var faturaDeHoje = AplicacaoEstorno.PrecisaDaFaturaDeHoje(parcelas, hoje)
            ? await faturas.ObterOuAbrirNaoPagaAsync(cartao.Id, CompetenciaFatura.De(hoje), agora, cancellationToken)
            : null;
        var aplicacao = AplicacaoEstorno.Aplicar(alvo, parcelas, faturaDeHoje, hoje, agora);
        foreach (var lancamento in aplicacao.Lancamentos)
        {
            faturas.Adicionar(lancamento);
        }

        await liberacao.LiberarAsync(cartao, alvo.Id.Valor, aplicacao.ValorAbatido, agora, cancellationToken);
        await reacao.ConcluirAsync(Decisao(alvo, EstadoEstorno.Aprovado, tardia), cancellationToken);
        metricas.RegistrarEstorno(ContratoEstorno.Tag(alvo.Origem), tardia ? "aprovado-tardio" : "aprovado");
        LogAprovado(logger, alvo.Id.Valor, compra.Id.Valor, aplicacao.ValorAbatido, tardia);
        return ResultadoAvisoEstorno.Aplicado;
    }

    private async Task<ResultadoAvisoEstorno?> RecusarAsync(AvisoEstornoDaBandeira aviso, CompraCartao compra, CancellationToken cancellationToken)
    {
        var ativo = await estornos.ObterAtivoAsync(compra.Id, cancellationToken);
        if (ativo is not { Estado: SituacaoEstorno.AguardandoBandeira })
        {
            return ResultadoAvisoEstorno.Ignorado;
        }

        if (ativo.EstornoBandeiraId is not { } idNaBandeira)
        {
            return null; // o envio ainda não foi gravado: a próxima busca traz o aviso de novo.
        }

        if (idNaBandeira != aviso.EstornoBandeiraId)
        {
            return ResultadoAvisoEstorno.Ignorado;
        }

        var motivo = string.IsNullOrWhiteSpace(aviso.Motivo) ? MotivoPadrao : aviso.Motivo;
        var recusa = ativo.Recusar(motivo, aviso.DecididoEm);
        if (!recusa.Sucesso || !recusa.Valor)
        {
            return ResultadoAvisoEstorno.Ignorado;
        }

        await reacao.ConcluirAsync(Decisao(ativo, EstadoEstorno.Recusado, tardia: false), cancellationToken);
        metricas.RegistrarEstorno(ContratoEstorno.Tag(ativo.Origem), "recusado");
        LogRecusado(logger, ativo.Id.Valor, compra.Id.Valor);
        return ResultadoAvisoEstorno.Aplicado;
    }

    internal static DecisaoEstorno Decisao(Estorno estorno, EstadoEstorno estado, bool tardia) =>
        new(EstornoRef.De(estorno.Id.Valor), estorno.CobrancaId, ContratoEstorno.Origem(estorno.Origem), estado, tardia, estorno.DecididoEm!.Value);

    [LoggerMessage(Level = LogLevel.Information, Message = "Aviso de estorno {AvisoId} ({Tipo}) processado: {Resultado}")]
    private static partial void LogProcessado(ILogger logger, Guid avisoId, string tipo, ResultadoAvisoEstorno resultado);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Aviso de estorno {AvisoId} da autorização {AutorizacaoBandeiraId}, que não é de nenhuma compra")]
    private static partial void LogCompraDesconhecida(ILogger logger, Guid avisoId, Guid autorizacaoBandeiraId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Aviso de estorno {AvisoId} adiado: o envio do estorno ainda não foi gravado")]
    private static partial void LogAdiado(ILogger logger, Guid avisoId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Estorno {EstornoId} da compra {CompraId} aprovado: abatido {ValorAbatido}, tardio {Tardia}")]
    private static partial void LogAprovado(ILogger logger, Guid estornoId, Guid compraId, decimal valorAbatido, bool tardia);

    [LoggerMessage(Level = LogLevel.Information, Message = "Estorno {EstornoId} da compra {CompraId} recusado pela bandeira")]
    private static partial void LogRecusado(ILogger logger, Guid estornoId, Guid compraId);
}
