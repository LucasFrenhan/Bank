using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

internal sealed record CancelarCobrancaComando(UsuarioId LojistaUsuarioId, string? CobrancaId);

/// <summary>
/// Cancela a própria cobrança pendente, com ela bloqueada (specs/014-cartao-credito-cobrancas, FR-013). A direcionada com
/// o prazo encerrado já não está pendente (specs/030-cobrancas-recebidas, FR-003). O evento <c>cobranca.cancelada</c> vai na
/// mesma transação (specs/030-cobrancas-recebidas, R7).
/// </summary>
internal sealed partial class CancelarCobranca(
    ICobrancaRepositorio cobrancas,
    ICobrancaConsultas consultas,
    IConsultasCartoes catalogo,
    IConsultasIdentidade identidade,
    InformacoesEstorno informacoes,
    IUnidadeDeCobrancas unidade,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasCobrancas metricas,
    ILogger<CancelarCobranca> logger)
{
    public async Task<Resultado<DetalheCobranca>> ExecutarAsync(CancelarCobrancaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var identificador = Entradas.LerIdentificador(comando.CobrancaId, ConsultarCobranca.CampoIdentificador);
        if (!identificador.Sucesso)
        {
            return Resultado.Falha<DetalheCobranca>(identificador.Erros);
        }

        var lojista = await identidade.ObterTitularAsync(comando.LojistaUsuarioId, cancellationToken);
        if (lojista is null)
        {
            return Resultado.Falha<DetalheCobranca>(ErrosIdentidade.UsuarioNaoEncontrado);
        }

        var id = CobrancaId.De(identificador.Valor);
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cobranca = await cobrancas.BloquearAsync(id, cancellationToken);
            var agora = relogio.AgoraEmMicrossegundos();
            var resultado = cobranca is null || cobranca.LojistaUsuarioId != comando.LojistaUsuarioId
                ? Resultado.Falha(ErrosCobranca.NaoEncontrada)
                : cobranca.Cancelar(agora, calendario.Hoje(agora).Data, lojista.NomeCompleto);
            if (!resultado.Sucesso)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return Resultado.Falha<DetalheCobranca>(resultado.Erros);
            }

            cobrancas.PublicarEncerramento(cobranca!);
            await unidade.ConfirmarAsync(cancellationToken);
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }

        metricas.RegistrarCobrancaCancelada();
        LogCancelada(logger, id.Valor);

        var dados = await consultas.ObterAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("A cobrança cancelada não foi encontrada.");
        return Resultado.Ok(await informacoes.CompletarAsync(comando.LojistaUsuarioId, DetalheCobranca.Para(comando.LojistaUsuarioId, dados, catalogo), cancellationToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cobrança {CobrancaId} cancelada pelo lojista")]
    private static partial void LogCancelada(ILogger logger, Guid cobrancaId);
}
