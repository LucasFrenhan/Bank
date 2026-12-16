using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

internal sealed record RecusarCobrancaComando(UsuarioId DestinatariaUsuarioId, string? CobrancaId);

/// <summary>
/// Recusa da cobrança direcionada pela destinatária (specs/030-cobrancas-recebidas, US3; FR-018 a FR-021; R4, R5): com a
/// cobrança bloqueada, a situação e o evento <c>cobranca.recusada</c> vão na mesma transação. Vale o dia do pedido (R3).
/// Para outra PF e para a cobrança por link, a resposta é a de uma cobrança inexistente.
/// </summary>
internal sealed partial class RecusarCobranca(
    ICobrancaRepositorio cobrancas,
    ICobrancaConsultas consultas,
    IConsultasCartoes catalogo,
    IConsultasIdentidade identidade,
    IUnidadeDeCobrancas unidade,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasCobrancas metricas,
    ILogger<RecusarCobranca> logger)
{
    public async Task<Resultado<DetalheCobranca>> ExecutarAsync(RecusarCobrancaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var agora = relogio.AgoraEmMicrossegundos();
        var identificador = Entradas.LerIdentificador(comando.CobrancaId, ConsultarCobranca.CampoIdentificador);
        if (!identificador.Sucesso)
        {
            return Resultado.Falha<DetalheCobranca>(identificador.Erros);
        }

        var destinataria = await identidade.ObterTitularAsync(comando.DestinatariaUsuarioId, cancellationToken);
        if (destinataria is null)
        {
            return Resultado.Falha<DetalheCobranca>(ErrosIdentidade.UsuarioNaoEncontrado);
        }

        var id = CobrancaId.De(identificador.Valor);
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cobranca = await cobrancas.BloquearAsync(id, cancellationToken);
            var resultado = cobranca is null || cobranca.DestinatarioUsuarioId != comando.DestinatariaUsuarioId
                ? Resultado.Falha(ErrosCobranca.NaoEncontrada)
                : cobranca.Recusar(agora, calendario.Hoje(agora).Data, destinataria.NomeCompleto);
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

        metricas.RegistrarCobrancaRecusada();
        LogRecusada(logger, id.Valor);

        var dados = await consultas.ObterAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("A cobrança recusada não foi encontrada.");
        return Resultado.Ok(DetalheCobranca.Para(comando.DestinatariaUsuarioId, dados, catalogo));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cobrança {CobrancaId} recusada pela destinatária")]
    private static partial void LogRecusada(ILogger logger, Guid cobrancaId);
}
