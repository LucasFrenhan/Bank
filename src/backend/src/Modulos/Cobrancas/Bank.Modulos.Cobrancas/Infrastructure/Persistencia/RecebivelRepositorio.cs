using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia;

/// <summary>Recebíveis (specs/014-cartao-credito-cobrancas, US6; research R8).</summary>
internal sealed class RecebivelRepositorio(CobrancasDbContext contexto) : IRecebivelRepositorio
{
    public const string ArquivoBloqueio = "Consultas/BloquearRecebivel.sql";

    public const string ArquivoBloqueioDaCobranca = "Consultas/BloquearRecebivelDaCobranca.sql";

    public Task<RecebivelBloqueado?> BloquearAsync(RecebivelId recebivelId, CancellationToken cancellationToken) =>
        BloquearAsync(ArquivoBloqueio, new NpgsqlParameter("id", recebivelId.Valor), cancellationToken);

    public Task<RecebivelBloqueado?> BloquearDaCobrancaAsync(CobrancaId cobrancaId, CancellationToken cancellationToken) =>
        BloquearAsync(ArquivoBloqueioDaCobranca, new NpgsqlParameter("cobranca_id", cobrancaId.Valor), cancellationToken);

    public Task<EstornoCobranca?> ObterEstornoAsync(EstornoRef estornoId, CancellationToken cancellationToken) =>
        contexto.EstornosCobranca.SingleOrDefaultAsync(e => e.EstornoId == estornoId, cancellationToken);

    public void Adicionar(EstornoCobranca estorno) => contexto.EstornosCobranca.Add(estorno);

    private async Task<RecebivelBloqueado?> BloquearAsync(string arquivo, NpgsqlParameter parametro, CancellationToken cancellationToken)
    {
        var recebiveis = await contexto.Recebiveis
            .FromSqlRaw(SqlCobrancas.Ler(arquivo), parametro)
            .ToListAsync(cancellationToken);
        if (recebiveis.SingleOrDefault() is not { } recebivel)
        {
            return null;
        }

        var descricao = await contexto.Cobrancas.AsNoTracking()
            .Where(c => c.Id == recebivel.CobrancaId)
            .Select(c => c.Descricao)
            .SingleAsync(cancellationToken);
        return new RecebivelBloqueado(recebivel, descricao);
    }

    public Task<RecebivelId?> ObterPorChaveAsync(UsuarioId lojista, Guid chaveIdempotencia, CancellationToken cancellationToken) =>
        contexto.Recebiveis.AsNoTracking()
            .Where(r => r.LojistaUsuarioId == lojista && r.ChaveIdempotencia == chaveIdempotencia)
            .Select(r => (RecebivelId?)r.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RecebivelId>> ListarDevidosAsync(DateOnly hoje, CancellationToken cancellationToken) =>
        await contexto.Recebiveis.AsNoTracking()
            .Where(r => r.Situacao == SituacaoRecebivel.Pendente && r.SuspensoEm == null && r.DataPrevista <= hoje)
            .OrderBy(r => r.DataPrevista)
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);
}
