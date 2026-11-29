using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Transferencias.Application.Abstracoes;
using Bank.Modulos.Transferencias.Application.Observabilidade;
using Bank.Modulos.Transferencias.Contratos;
using Bank.Modulos.Transferencias.Domain;
using Bank.SharedKernel;

namespace Bank.Modulos.Transferencias.Application.Transferencias;

/// <summary>Identificador como chega da rota (texto); inválido vira erro no campo.</summary>
internal sealed record ConsultarTransferenciaConsulta(UsuarioId UsuarioId, string? TransferenciaId);

/// <summary>
/// Reabre o comprovante de uma transferência para o pagador ou o recebedor
/// (specs/008-consulta-transferencia: US1–US3; data-model "Regra de acesso"). Inexistente e
/// "não participa" seguem o mesmo caminho e recebem o mesmo erro (FR-004).
/// </summary>
internal sealed class ConsultarTransferencia(ITransferenciaRepositorio transferencias, IConsultasIdentidade identidade, MetricasTransferencias metricas)
{
    public const string CampoIdentificador = "transferenciaId";

    public async Task<Resultado<Comprovante>> ExecutarAsync(ConsultarTransferenciaConsulta consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        if (!Guid.TryParse(consulta.TransferenciaId, out var transferenciaId) || transferenciaId == Guid.Empty)
        {
            metricas.RegistrarConsulta("invalida");
            return Resultado.Falha<Comprovante>(Erro.Validacao(CampoIdentificador, "Informe um identificador de transferência válido."));
        }

        var comprovante = await transferencias.ObterComprovantePorIdAsync(TransferenciaId.De(transferenciaId), cancellationToken);
        var ehPagador = comprovante?.Pagador.UsuarioId == consulta.UsuarioId;
        var ehRecebedor = comprovante?.Recebedor.UsuarioId == consulta.UsuarioId;

        if (comprovante is null || (!ehPagador && !ehRecebedor))
        {
            metricas.RegistrarConsulta("nao-encontrada");
            return Resultado.Falha<Comprovante>(ErrosTransferencia.TransferenciaNaoEncontrada);
        }

        metricas.RegistrarConsulta("encontrada");
        return Resultado.Ok(comprovante with
        {
            // A chave é um dado do envio do pagador (FR-003).
            ChaveIdempotencia = ehPagador ? comprovante.ChaveIdempotencia : null,
            Pagador = comprovante.Pagador with { Documento = identidade.OcultarDocumento(comprovante.Pagador.Documento) },
        });
    }
}
