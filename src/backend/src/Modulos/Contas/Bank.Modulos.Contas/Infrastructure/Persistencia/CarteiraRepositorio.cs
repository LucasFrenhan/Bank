using Bank.Modulos.Contas.Application.Abstracoes;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bank.Modulos.Contas.Infrastructure.Persistencia;

/// <summary>
/// Bloqueio e lançamentos das carteiras (specs/014-cartao-credito-cobrancas, FR-034, research R8; specs/019-modulo-contas,
/// research R4). O bloqueio é o mesmo SQL de antes, em ordem de identificador (anti-deadlock da transferência).
/// </summary>
internal sealed class CarteiraRepositorio(ContasDbContext contexto) : ICarteiraRepositorio
{
    public const string ArquivoBloqueio = "Consultas/BloquearCarteiras.sql";

    public bool EmTransacao => contexto.Database.CurrentTransaction is not null;

    public async Task<IReadOnlyList<Carteira>> BloquearAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken)
    {
        // Parâmetro de SQL puro: o conversor do EF não atua aqui, então vai o Guid (issue #43). A ordem também está no SQL.
        Guid[] ids = [.. carteiras.Select(c => c.Valor).Distinct().Order()];
        return await contexto.Carteiras
            .FromSqlRaw(SqlContas.Ler(ArquivoBloqueio), new NpgsqlParameter("ids", ids))
            .ToListAsync(cancellationToken);
    }

    public Carteira? JaBloqueada(CarteiraId carteiraId) =>
        contexto.Carteiras.Local.FirstOrDefault(c => c.Id == carteiraId);

    public void Adicionar(Lancamento lancamento) => contexto.Lancamentos.Add(lancamento);

    public async Task<IReadOnlyList<Divida>> ListarDividasAbertasAsync(CarteiraId carteiraId, CancellationToken cancellationToken)
    {
        // As já rastreadas nesta transação primeiro (uma dívida registrada e ainda não gravada também é quitada).
        var locais = contexto.Dividas.Local.Where(d => d.CarteiraId == carteiraId && !d.Quitada).ToList();
        var gravadas = await contexto.Dividas
            .Where(d => d.CarteiraId == carteiraId && d.QuitadaEm == null)
            .OrderBy(d => d.CriadaEm).ThenBy(d => d.Id)
            .ToListAsync(cancellationToken);
        return [.. gravadas.Union(locais).Where(d => !d.Quitada).OrderBy(d => d.CriadaEm).ThenBy(d => d.Id.Valor)];
    }

    public void Adicionar(Divida divida) => contexto.Dividas.Add(divida);

    public void Adicionar(PagamentoDivida pagamento) => contexto.PagamentosDivida.Add(pagamento);

    public void AdicionarNova(Carteira carteira, Lancamento? abertura)
    {
        contexto.Carteiras.Add(carteira);
        if (abertura is not null)
        {
            contexto.Lancamentos.Add(abertura);
        }
    }
}
