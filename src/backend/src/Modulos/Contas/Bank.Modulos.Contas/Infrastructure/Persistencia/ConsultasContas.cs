using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;

namespace Bank.Modulos.Contas.Infrastructure.Persistencia;

/// <summary>
/// Consultas do contrato de Contas (specs/019-modulo-contas, research R8): carteira do usuário com os dados bancários e o
/// nome do banco (specs/012-dados-bancarios-carteira, FR-009), usuários das carteiras em lote e o razão paginado
/// (specs/006-transferencias, research R8: índice <c>ix_lancamentos_extrato</c>). Leituras sem rastreamento, só das
/// tabelas de Contas.
/// </summary>
internal sealed class ConsultasContas(ContasDbContext contexto) : IConsultasContas
{
    public Task<CarteiraDoUsuario?> ObterCarteiraDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        (from c in contexto.Carteiras.AsNoTracking()
         where c.UsuarioId == usuarioId
         join b in contexto.Bancos on c.CodigoBanco equals b.Codigo
         select new CarteiraDoUsuario(
             c.Id,
             c.UsuarioId,
             c.Saldo,
             c.Moeda,
             c.AtualizadoEm,
             new DadosContaBancaria(c.CodigoBanco, b.Nome, c.Agencia, c.NumeroConta, c.DigitoConta, c.TipoContaBancaria),
             contexto.Dividas.Where(d => d.CarteiraId == c.Id && d.QuitadaEm == null).Sum(d => (decimal?)d.ValorRestante) ?? 0m))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<CarteiraId, UsuarioId>> ObterUsuariosDasCarteirasAsync(
        IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(carteiras);
        if (carteiras.Count == 0)
        {
            return new Dictionary<CarteiraId, UsuarioId>();
        }

        var ids = carteiras.Distinct().ToList();
        return await contexto.Carteiras.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.UsuarioId, cancellationToken);
    }

    public async Task<PaginaRazao> ObterRazaoAsync(
        CarteiraId carteiraId, DirecaoLancamento? direcao, int deslocamento, int quantidade, CancellationToken cancellationToken)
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

        var itens = lancamentos
            .Select(l => new ItemRazao(
                l.Id,
                l.Tipo,
                l.Direcao,
                l.TipoOrigem is { } tipo && l.OrigemId is { } id ? new OrigemLancamento(tipo, id) : null,
                l.Valor,
                l.Descricao,
                l.CriadoEm))
            .ToList();

        return new PaginaRazao(itens, total);
    }
}
