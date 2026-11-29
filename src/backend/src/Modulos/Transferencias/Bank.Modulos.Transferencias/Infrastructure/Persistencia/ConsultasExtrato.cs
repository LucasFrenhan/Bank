using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Transferencias.Application.Abstracoes;
using Bank.Modulos.Transferencias.Contratos;
using Bank.Modulos.Transferencias.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Transferencias.Infrastructure.Persistencia;

/// <summary>
/// Extrato paginado (specs/006-transferencias, research R8) composto do lado de Transferências
/// (specs/019-modulo-contas, research R8): a página do razão vem do contrato de Contas; as transferências da página, em
/// lote, dão a carteira da contraparte (a outra ponta); o usuário dela vem do contrato de Contas e nome, documento e tipo
/// de conta, do contrato de Identidade. Sem join entre schemas, e Contas não conhece transferências.
/// </summary>
internal sealed class ConsultasExtrato(TransferenciasDbContext contexto, IConsultasContas contas, IConsultasIdentidade identidade) : IExtratoConsultas
{
    public async Task<PaginaExtrato> ObterAsync(CarteiraId carteiraId, DirecaoLancamento? direcao, int deslocamento, int quantidade, CancellationToken cancellationToken)
    {
        var razao = await contas.ObterRazaoAsync(carteiraId, direcao, deslocamento, quantidade, cancellationToken);

        var transferencias = razao.Itens.Select(DaTransferencia).OfType<TransferenciaId>().Distinct().ToList();
        var outrasPontas = await contexto.Transferencias.AsNoTracking()
            .Where(t => transferencias.Contains(t.Id))
            .Select(t => new { t.Id, Carteira = t.CarteiraOrigemId == carteiraId ? t.CarteiraDestinoId : t.CarteiraOrigemId })
            .ToListAsync(cancellationToken);
        var usuarios = await contas.ObterUsuariosDasCarteirasAsync([.. outrasPontas.Select(p => p.Carteira)], cancellationToken);
        var titulares = await identidade.ObterTitularesAsync([.. usuarios.Values], cancellationToken);
        var contrapartes = outrasPontas
            .Where(p => usuarios.TryGetValue(p.Carteira, out var usuario) && titulares.ContainsKey(usuario))
            .ToDictionary(p => p.Id, p => titulares[usuarios[p.Carteira]]);

        var itens = razao.Itens
            .Select(l => new ItemExtrato(
                l.LancamentoId,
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

        return new PaginaExtrato(itens, razao.TotalItens);
    }

    private static TransferenciaId? DaTransferencia(ItemRazao item) =>
        item.Origem is { Tipo: TipoOrigem.Transferencia } origem ? TransferenciaId.De(origem.Id.Valor) : null;
}
