using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia;

/// <summary>
/// Leitura de cobranças (specs/014-cartao-credito-cobrancas, FR-011, FR-012). Nome e documento do lojista vêm do contrato
/// de Identidade, sem join entre schemas (specs/018-modulo-identidade, research R7); sem lojista, a cobrança não aparece,
/// como no join interno anterior. Nome e documento mascarado da destinatária vêm do mesmo contrato
/// (specs/028-notificacoes-clientes, FR-024, FR-029).
/// </summary>
internal sealed class CobrancaConsultas(CobrancasDbContext contexto, IConsultasIdentidade identidade) : ICobrancaConsultas
{
    public async Task<DadosCobranca?> ObterAsync(CobrancaId cobrancaId, CancellationToken cancellationToken) =>
        (await ProjetarAsync(contexto.Cobrancas.Where(c => c.Id == cobrancaId), cancellationToken)).SingleOrDefault();

    public async Task<DadosCobranca?> ObterPorCodigoAsync(CodigoCobranca codigo, CancellationToken cancellationToken) =>
        (await ProjetarAsync(contexto.Cobrancas.Where(c => c.Codigo == codigo), cancellationToken)).SingleOrDefault();

    public async Task<Pagina<DadosCobranca>> ListarDoLojistaAsync(UsuarioId lojista, StatusCobranca? status, int deslocamento, int quantidade, CancellationToken cancellationToken)
    {
        var consulta = contexto.Cobrancas.Where(c => c.LojistaUsuarioId == lojista);
        if (status is { } filtro)
        {
            consulta = consulta.Where(c => c.Status == filtro);
        }

        var total = await consulta.CountAsync(cancellationToken);
        var pagina = consulta.OrderByDescending(c => c.CriadoEm).ThenByDescending(c => c.Id).Skip(deslocamento).Take(quantidade);
        var itens = await ProjetarAsync(pagina, cancellationToken);

        return new Pagina<DadosCobranca>([.. itens.OrderByDescending(i => i.CriadoEm).ThenByDescending(i => i.CobrancaId.Valor)], total);
    }

    public async Task<IReadOnlyDictionary<CobrancaId, DadosEstornoCobrador>> ObterDadosEstornoAsync(
        IReadOnlyCollection<CobrancaId> cobrancas, CancellationToken cancellationToken)
    {
        var ids = cobrancas.ToList();
        var recebiveis = await contexto.Recebiveis.AsNoTracking().Where(r => ids.Contains(r.CobrancaId)).ToListAsync(cancellationToken);
        var estornos = await contexto.EstornosCobranca.AsNoTracking().Where(e => ids.Contains(e.CobrancaId)).ToListAsync(cancellationToken);
        return recebiveis.ToDictionary(
            r => r.CobrancaId,
            r => new DadosEstornoCobrador(
                r.ValorRecebido,
                estornos.Where(e => e.CobrancaId == r.CobrancaId).ToDictionary(e => e.EstornoId.Valor, e => e.Valor)));
    }

    private async Task<List<DadosCobranca>> ProjetarAsync(IQueryable<Cobranca> cobrancas, CancellationToken cancellationToken)
    {
        var lidas = await cobrancas.AsNoTracking().ToListAsync(cancellationToken);
        var titulares = await identidade.ObterTitularesAsync(
            [.. lidas.Select(c => c.LojistaUsuarioId).Concat(lidas.Where(c => c.DestinatarioUsuarioId is not null).Select(c => c.DestinatarioUsuarioId!.Value)).Distinct()],
            cancellationToken);

        return
        [
            .. from c in lidas
               where titulares.ContainsKey(c.LojistaUsuarioId)
               let lojista = titulares[c.LojistaUsuarioId]
               select new DadosCobranca(
                   c.Id, c.Codigo, c.LojistaUsuarioId, lojista.NomeCompleto, lojista.Documento, c.Valor, c.Descricao, c.Status, c.CriadoEm, c.PagaEm, c.CanceladaEm,
                   c.PagadorUsuarioId, c.CodigoBandeira, c.UltimosDigitosCartao, c.CodigoAutorizacao, c.UltimaRecusaMotivo, c.UltimaRecusaEm,
                   c.DestinatarioUsuarioId, Destinatario(c.DestinatarioUsuarioId, titulares)),
        ];
    }

    private DestinatarioCobranca? Destinatario(UsuarioId? destinatario, IReadOnlyDictionary<UsuarioId, TitularIdentidade> titulares) =>
        destinatario is { } id && titulares.TryGetValue(id, out var titular)
            ? new DestinatarioCobranca(id, titular.NomeCompleto, identidade.OcultarDocumento(titular.Documento))
            : null;
}
