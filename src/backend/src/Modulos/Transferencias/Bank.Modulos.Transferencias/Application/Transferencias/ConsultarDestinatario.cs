using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Transferencias.Application.Observabilidade;
using Bank.Modulos.Transferencias.Domain;
using Bank.SharedKernel;

namespace Bank.Modulos.Transferencias.Application.Transferencias;

internal sealed record DestinatarioConsultado(string Nome, TipoConta TipoConta);

/// <summary>
/// Confirma o destinatário pelo documento antes do envio (spec 006, US1a; FR-009a/FR-009b):
/// devolve só nome e tipo de conta. Sem logs; documento e nome não vão para a telemetria. O usuário vem do contrato de
/// Identidade (specs/018-modulo-identidade, research R7).
/// </summary>
internal sealed class ConsultarDestinatario(IConsultasIdentidade identidade, MetricasTransferencias metricas)
{
    public const string Campo = "documento";

    public async Task<Resultado<DestinatarioConsultado>> ExecutarAsync(UsuarioId pagadorUsuarioId, string? documento, CancellationToken cancellationToken)
    {
        var normalizado = identidade.NormalizarDocumento(documento, Campo);
        if (!normalizado.Sucesso)
        {
            return Responder("invalido", Resultado.Falha<DestinatarioConsultado>(normalizado.Erros));
        }

        var destino = await identidade.ObterPorDocumentoAsync(normalizado.Valor, cancellationToken);
        if (destino is null)
        {
            return Responder("nao-encontrado", Resultado.Falha<DestinatarioConsultado>(ErrosTransferencia.DestinatarioNaoEncontrado));
        }

        return destino.UsuarioId == pagadorUsuarioId
            ? Responder("autotransferencia", Resultado.Falha<DestinatarioConsultado>(ErrosTransferencia.Autotransferencia))
            : Responder("encontrado", Resultado.Ok(new DestinatarioConsultado(destino.Nome, destino.TipoConta)));
    }

    private Resultado<DestinatarioConsultado> Responder(string resultado, Resultado<DestinatarioConsultado> resposta)
    {
        metricas.RegistrarConsultaDestinatario(resultado);
        return resposta;
    }
}
