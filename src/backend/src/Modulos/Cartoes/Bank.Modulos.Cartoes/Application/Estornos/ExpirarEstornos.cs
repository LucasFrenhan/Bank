using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Application.Estornos;

/// <summary>
/// Expiração dos estornos sem decisão da bandeira (specs/027-pagamento-parcial-estorno, FR-012a; research R7): aguardando
/// há mais de <c>Cartoes:Estorno:ExpiraApos</c> desde o envio (sem envio não expira). Cada estorno na própria transação,
/// com a mesma ordem de bloqueios da decisão; o cobrador recebe de volta o débito ou o recebível.
/// </summary>
internal sealed partial class ExpirarEstornos(
    ICartaoRepositorio cartoes,
    IEstornoRepositorio estornos,
    IReacaoEstorno reacao,
    IUnidadeDeCartoes unidade,
    IOptionsMonitor<CartoesOptions> opcoes,
    TimeProvider relogio,
    MetricasCartoes metricas,
    ILogger<ExpirarEstornos> logger)
{
    /// <summary>Os estornos que já passaram do prazo, até o lote.</summary>
    public Task<IReadOnlyList<EstornoId>> ListarAsync(CancellationToken cancellationToken)
    {
        var configuracao = opcoes.CurrentValue.Estorno;
        return estornos.ListarAExpirarAsync(relogio.GetUtcNow() - configuracao.ExpiraApos, configuracao.Lote, cancellationToken);
    }

    /// <summary>Expira um estorno; falso se ele já foi decidido ou ainda está no prazo.</summary>
    public async Task<bool> ExpirarAsync(EstornoId estornoId, CancellationToken cancellationToken)
    {
        var referencia = await estornos.ObterReferenciaAsync(estornoId, cancellationToken);
        if (referencia is null)
        {
            return false;
        }

        await unidade.IniciarAsync(cancellationToken);
        try
        {
            await reacao.PrepararAsync(referencia.Cobranca, cancellationToken);
            _ = await cartoes.BloquearAsync(referencia.CartaoId, cancellationToken)
                ?? throw new InvalidOperationException("O cartão da compra não foi encontrado para bloqueio.");
            var estorno = await estornos.ObterAsync(estornoId, cancellationToken)
                ?? throw new InvalidOperationException("O estorno não foi encontrado.");
            var agora = relogio.AgoraEmMicrossegundos();
            if (estorno.EnviadoEm is not { } enviadoEm || agora - enviadoEm <= opcoes.CurrentValue.Estorno.ExpiraApos || !estorno.Expirar(agora).Sucesso)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return false;
            }

            await reacao.ConcluirAsync(ReceberAvisoEstorno.Decisao(estorno, EstadoEstorno.Expirado, tardia: false), cancellationToken);
            await unidade.ConfirmarAsync(cancellationToken);
            metricas.RegistrarEstorno(ContratoEstorno.Tag(estorno.Origem), "expirado");
            LogExpirado(logger, estorno.Id.Valor, estorno.CompraId.Valor);
            return true;
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Estorno {EstornoId} da compra {CompraId} expirado sem decisão da bandeira")]
    private static partial void LogExpirado(ILogger logger, Guid estornoId, Guid compraId);
}
