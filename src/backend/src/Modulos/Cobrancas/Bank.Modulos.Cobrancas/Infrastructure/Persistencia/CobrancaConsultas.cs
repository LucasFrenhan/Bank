using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Calendario;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia;

/// <summary>
/// Leitura de cobranças (specs/014-cartao-credito-cobrancas, FR-011, FR-012). Nome e documento do lojista vêm do contrato
/// de Identidade, sem join entre schemas (specs/018-modulo-identidade, research R7); sem lojista, a cobrança não aparece,
/// como no join interno anterior. Nome e documento mascarado da destinatária vêm do mesmo contrato
/// (specs/028-notificacoes-clientes, FR-024, FR-029). A situação e os filtros consideram o prazo no dia de Brasília
/// (specs/030-cobrancas-recebidas, R2).
/// </summary>
internal sealed class CobrancaConsultas(
    CobrancasDbContext contexto, IConsultasIdentidade identidade, CalendarioBrasilia calendario, TimeProvider relogio) : ICobrancaConsultas
{
    public async Task<DadosCobranca?> ObterAsync(CobrancaId cobrancaId, CancellationToken cancellationToken) =>
        (await ProjetarAsync(contexto.Cobrancas.Where(c => c.Id == cobrancaId), Hoje(), cancellationToken)).SingleOrDefault();

    public async Task<DadosCobranca?> ObterPorCodigoAsync(CodigoCobranca codigo, CancellationToken cancellationToken) =>
        (await ProjetarAsync(contexto.Cobrancas.Where(c => c.Codigo == codigo), Hoje(), cancellationToken)).SingleOrDefault();

    public Task<Pagina<DadosCobranca>> ListarDoLojistaAsync(UsuarioId lojista, StatusCobranca? status, int deslocamento, int quantidade, CancellationToken cancellationToken) =>
        ListarAsync(contexto.Cobrancas.Where(c => c.LojistaUsuarioId == lojista), status, deslocamento, quantidade, cancellationToken);

    public Task<Pagina<DadosCobranca>> ListarDaDestinatariaAsync(UsuarioId destinataria, StatusCobranca? status, int deslocamento, int quantidade, CancellationToken cancellationToken) =>
        ListarAsync(contexto.Cobrancas.Where(c => c.DestinatarioUsuarioId == destinataria), status, deslocamento, quantidade, cancellationToken);

    private async Task<Pagina<DadosCobranca>> ListarAsync(
        IQueryable<Cobranca> cobrancas, StatusCobranca? status, int deslocamento, int quantidade, CancellationToken cancellationToken)
    {
        var hoje = Hoje(); // um só dia para o filtro e a situação de cada item
        var consulta = NaSituacao(cobrancas, status, hoje);
        var total = await consulta.CountAsync(cancellationToken);
        var pagina = consulta.OrderByDescending(c => c.CriadoEm).ThenByDescending(c => c.Id).Skip(deslocamento).Take(quantidade);
        var itens = await ProjetarAsync(pagina, hoje, cancellationToken);

        return new Pagina<DadosCobranca>([.. itens.OrderByDescending(i => i.CriadoEm).ThenByDescending(i => i.CobrancaId.Valor)], total);
    }

    /// <summary><see cref="Cobranca.StatusEm(DateOnly)"/> traduzida para a consulta (R2).</summary>
    private static IQueryable<Cobranca> NaSituacao(IQueryable<Cobranca> cobrancas, StatusCobranca? status, DateOnly hoje) => status switch
    {
        null => cobrancas,
        StatusCobranca.Pendente => cobrancas.Where(c => c.Status == StatusCobranca.Pendente && (c.ValidaAte == null || c.ValidaAte >= hoje)),
        StatusCobranca.Expirada => cobrancas.Where(c => c.Status == StatusCobranca.Expirada || (c.Status == StatusCobranca.Pendente && c.ValidaAte < hoje)),
        { } outra => cobrancas.Where(c => c.Status == outra),
    };

    private DateOnly Hoje() => calendario.Hoje(relogio.GetUtcNow()).Data;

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

    private async Task<List<DadosCobranca>> ProjetarAsync(IQueryable<Cobranca> cobrancas, DateOnly hoje, CancellationToken cancellationToken)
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
                   c.Id, c.Codigo, c.LojistaUsuarioId, lojista.NomeCompleto, lojista.Documento, c.Valor, c.Descricao, c.StatusEm(hoje), c.CriadoEm, c.PagaEm, c.CanceladaEm,
                   c.PagadorUsuarioId, c.CodigoBandeira, c.UltimosDigitosCartao, c.CodigoAutorizacao, c.UltimaRecusaMotivo, c.UltimaRecusaEm,
                   c.DestinatarioUsuarioId, Destinatario(c.DestinatarioUsuarioId, titulares), c.ValidaAte, c.RecusadaEm),
        ];
    }

    private DestinatarioCobranca? Destinatario(UsuarioId? destinatario, IReadOnlyDictionary<UsuarioId, TitularIdentidade> titulares) =>
        destinatario is { } id && titulares.TryGetValue(id, out var titular)
            ? new DestinatarioCobranca(id, titular.NomeCompleto, identidade.OcultarDocumento(titular.Documento))
            : null;
}
