using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Transferencias.Application.Abstracoes;
using Bank.Modulos.Transferencias.Contratos;
using Bank.Modulos.Transferencias.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Transferencias.Infrastructure.Persistencia;

/// <summary>
/// Leitura de transferências gravadas: idempotência (specs/006-transferencias, R4) e consulta por
/// identificador (specs/008-consulta-transferencia, R1) e soma do dia (specs/009, R3). Uma única projeção garante o mesmo
/// comprovante nos dois casos; os documentos saem sem máscara. Os usuários das carteiras vêm do contrato de Contas e
/// os titulares do de Identidade, sem join entre schemas (specs/018-modulo-identidade, research R7; specs/019, R8).
/// </summary>
internal sealed class TransferenciaRepositorio(TransferenciasDbContext contexto, IConsultasContas contas, IConsultasIdentidade identidade) : ITransferenciaRepositorio
{
    public Task<Comprovante?> ObterComprovantePorChaveAsync(CarteiraId carteiraOrigemId, Guid chaveIdempotencia, CancellationToken cancellationToken) =>
        ObterAsync(contexto.Transferencias.Where(t => t.CarteiraOrigemId == carteiraOrigemId && t.ChaveIdempotencia == chaveIdempotencia), cancellationToken);

    public Task<Comprovante?> ObterComprovantePorIdAsync(TransferenciaId transferenciaId, CancellationToken cancellationToken) =>
        ObterAsync(contexto.Transferencias.Where(t => t.Id == transferenciaId), cancellationToken);

    public async Task<decimal> SomarEnviadasAsync(CarteiraId carteiraOrigemId, DateTimeOffset inicioUtc, DateTimeOffset fimUtc, CancellationToken cancellationToken) =>
        await contexto.Transferencias
            .Where(t => t.CarteiraOrigemId == carteiraOrigemId && t.CriadoEm >= inicioUtc && t.CriadoEm < fimUtc)
            .SumAsync(t => (decimal?)t.Valor, cancellationToken) ?? 0m;

    private async Task<Comprovante?> ObterAsync(IQueryable<Transferencia> transferencias, CancellationToken cancellationToken)
    {
        var transferencia = await transferencias.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (transferencia is null)
        {
            return null;
        }

        // Usuários das carteiras pelo contrato de Contas, sem join entre schemas (specs/019-modulo-contas, research R8).
        var usuarios = await contas.ObterUsuariosDasCarteirasAsync([transferencia.CarteiraOrigemId, transferencia.CarteiraDestinoId], cancellationToken);
        if (!usuarios.TryGetValue(transferencia.CarteiraOrigemId, out var pagadorId) || !usuarios.TryGetValue(transferencia.CarteiraDestinoId, out var recebedorId))
        {
            return null;
        }

        var titulares = await identidade.ObterTitularesAsync([pagadorId, recebedorId], cancellationToken);
        if (!titulares.TryGetValue(pagadorId, out var pagador) || !titulares.TryGetValue(recebedorId, out var recebedor))
        {
            return null;
        }

        return new Comprovante(
            transferencia.Id,
            transferencia.ChaveIdempotencia,
            new PagadorComprovante(pagadorId, pagador.NomeCompleto, pagador.Documento),
            new RecebedorComprovante(recebedorId, recebedor.NomeCompleto, recebedor.Documento, recebedor.TipoConta),
            transferencia.Valor,
            transferencia.Descricao,
            transferencia.Status,
            transferencia.CriadoEm);
    }
}
