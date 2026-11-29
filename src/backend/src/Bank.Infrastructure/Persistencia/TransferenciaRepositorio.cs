using Bank.Application.Abstracoes;
using Bank.Domain.Carteiras;
using Bank.Domain.Transferencias;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;

namespace Bank.Infrastructure.Persistencia;

/// <summary>
/// Leitura de transferências gravadas: idempotência (specs/006-transferencias, R4) e consulta por
/// identificador (specs/008-consulta-transferencia, R1) e soma do dia (specs/009, R3). Uma única projeção garante o mesmo
/// comprovante nos dois casos; os documentos saem sem máscara. Pagador e recebedor vêm do contrato de Identidade, sem
/// join entre schemas (specs/018-modulo-identidade, research R7).
/// </summary>
internal sealed class TransferenciaRepositorio(BankDbContext contexto, IConsultasIdentidade identidade) : ITransferenciaRepositorio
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
        var dados = await (
            from t in transferencias.AsNoTracking()
            join origem in contexto.Carteiras on t.CarteiraOrigemId equals origem.Id
            join destino in contexto.Carteiras on t.CarteiraDestinoId equals destino.Id
            select new { Transferencia = t, PagadorId = origem.UsuarioId, RecebedorId = destino.UsuarioId })
            .SingleOrDefaultAsync(cancellationToken);

        if (dados is null)
        {
            return null;
        }

        var titulares = await identidade.ObterTitularesAsync([dados.PagadorId, dados.RecebedorId], cancellationToken);
        if (!titulares.TryGetValue(dados.PagadorId, out var pagador) || !titulares.TryGetValue(dados.RecebedorId, out var recebedor))
        {
            return null;
        }

        var transferencia = dados.Transferencia;
        return new Comprovante(
            transferencia.Id,
            transferencia.ChaveIdempotencia,
            new PagadorComprovante(dados.PagadorId, pagador.NomeCompleto, pagador.Documento),
            new RecebedorComprovante(dados.RecebedorId, recebedor.NomeCompleto, recebedor.Documento, recebedor.TipoConta),
            transferencia.Valor,
            transferencia.Descricao,
            transferencia.Status,
            transferencia.CriadoEm);
    }
}
