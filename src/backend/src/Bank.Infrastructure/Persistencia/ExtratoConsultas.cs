using Bank.Application.Abstracoes;
using Bank.Domain.Carteiras;
using Bank.Domain.Transferencias;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;

namespace Bank.Infrastructure.Persistencia;

/// <summary>
/// Extrato paginado sobre o razão (specs/006-transferencias, research R8): índice
/// <c>ix_lancamentos_extrato</c>; contrapartes buscadas em lote para a página, com nome, documento e tipo de conta vindos
/// do contrato de Identidade (specs/018-modulo-identidade, research R7).
/// </summary>
internal sealed class ExtratoConsultas(BankDbContext contexto, IConsultasIdentidade identidade) : IExtratoConsultas
{
    public async Task<PaginaExtrato> ObterAsync(CarteiraId carteiraId, DirecaoLancamento? direcao, int deslocamento, int quantidade, CancellationToken cancellationToken)
    {
        var consulta = contexto.Lancamentos.AsNoTracking().Where(l => l.CarteiraId == carteiraId);
        if (direcao is { } filtro)
        {
            consulta = consulta.Where(l => l.Direcao == filtro);
        }

        var total = await consulta.CountAsync(cancellationToken);
        var lancamentos = await consulta
            .OrderByDescending(l => l.CriadoEm)
            .ThenByDescending(l => l.Id)
            .Skip(deslocamento)
            .Take(quantidade)
            .ToListAsync(cancellationToken);

        // Transferências da página pela origem do lançamento (specs/019-modulo-contas, research R2, fase 2).
        var transferencias = lancamentos.Select(DaTransferencia).OfType<TransferenciaId>().ToList();
        var usuariosContraparte = await (
            from t in contexto.Transferencias.AsNoTracking()
            where transferencias.Contains(t.Id)
            join carteira in contexto.Carteiras on (t.CarteiraOrigemId == carteiraId ? t.CarteiraDestinoId : t.CarteiraOrigemId) equals carteira.Id
            select new { t.Id, carteira.UsuarioId })
            .ToListAsync(cancellationToken);
        var titulares = await identidade.ObterTitularesAsync([.. usuariosContraparte.Select(c => c.UsuarioId)], cancellationToken);
        var contrapartes = usuariosContraparte
            .Where(c => titulares.ContainsKey(c.UsuarioId))
            .ToDictionary(c => c.Id, c => titulares[c.UsuarioId]);

        var itens = lancamentos
            .Select(l => new ItemExtrato(
                l.Id,
                l.Tipo,
                l.Direcao,
                DaTransferencia(l),
                DaTransferencia(l) is { } id && contrapartes.TryGetValue(id, out var c)
                    ? new ContraparteExtrato(c.NomeCompleto, c.Documento, c.TipoConta)
                    : null,
                l.Valor,
                l.Descricao,
                l.CriadoEm))
            .ToList();

        return new PaginaExtrato(itens, total);
    }

    private static TransferenciaId? DaTransferencia(Lancamento lancamento) =>
        lancamento.TipoOrigem == TipoOrigem.Transferencia ? TransferenciaId.De(lancamento.OrigemId!.Value.Valor) : null;
}
