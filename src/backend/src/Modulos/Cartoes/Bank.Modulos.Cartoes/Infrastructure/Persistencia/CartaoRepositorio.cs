using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia;

/// <summary>Cartões (specs/014-cartao-credito-cobrancas, US1; research R4, R8).</summary>
internal sealed class CartaoRepositorio(CartoesDbContext contexto) : ICartaoRepositorio
{
    public const string ArquivoBloqueio = "Consultas/BloquearCartao.sql";

    public bool EmTransacao => contexto.Database.CurrentTransaction is not null;

    public Task<Cartao?> ObterDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        contexto.Cartoes.AsNoTracking().SingleOrDefaultAsync(c => c.UsuarioId == usuarioId, cancellationToken);

    public Task<Cartao?> ObterAsync(CartaoId cartaoId, CancellationToken cancellationToken) =>
        contexto.Cartoes.AsNoTracking().SingleOrDefaultAsync(c => c.Id == cartaoId, cancellationToken);

    public async Task<Cartao?> BloquearAsync(CartaoId cartaoId, CancellationToken cancellationToken)
    {
        var cartoes = await contexto.Cartoes
            .FromSqlRaw(SqlCartoes.Ler(ArquivoBloqueio), new NpgsqlParameter("id", cartaoId.Valor))
            .ToListAsync(cancellationToken);
        return cartoes.SingleOrDefault();
    }

    public void Adicionar(Cartao cartao) => contexto.Cartoes.Add(cartao);

    public void Adicionar(AutorizacaoCartao autorizacao) => contexto.AutorizacoesCartao.Add(autorizacao);

    public void Adicionar(CompraCartao compra) => contexto.ComprasCartao.Add(compra);

    /// <summary>A consulta que era do pagamento de cobrança (specs/021-modulo-cartoes, research R6): autorização e compra, as duas de Cartões.</summary>
    public Task<AutorizacaoAprovadaPorChave?> ObterAprovadoPorChaveAsync(UsuarioId pagador, Guid chaveIdempotencia, CancellationToken cancellationToken) =>
        (
            from autorizacao in contexto.AutorizacoesCartao.AsNoTracking()
            where autorizacao.PagadorUsuarioId == pagador
                && autorizacao.ChaveIdempotencia == chaveIdempotencia
                && autorizacao.Resultado == ResultadoAutorizacao.Aprovada
            join compra in contexto.ComprasCartao on autorizacao.Id equals compra.AutorizacaoId
            select new AutorizacaoAprovadaPorChave(
                autorizacao.CobrancaId,
                autorizacao.Valor,
                autorizacao.CodigoBandeira!,
                autorizacao.UltimosDigitos,
                autorizacao.CodigoAutorizacao!,
                compra.Estabelecimento,
                autorizacao.CriadoEm,
                autorizacao.Parcelas,
                autorizacao.Total))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<RegistroInicialBandeira?> ObterRegistroInicialAsync(CartaoId cartaoId, CancellationToken cancellationToken) =>
        contexto.RegistrosIniciaisBandeira.SingleOrDefaultAsync(r => r.CartaoId == cartaoId, cancellationToken);

    public void Remover(RegistroInicialBandeira registro) => contexto.RegistrosIniciaisBandeira.Remove(registro);

    public async Task<IReadOnlyList<CartaoId>> ListarPendentesAsync(int lote, CancellationToken cancellationToken) =>
        await contexto.Cartoes.AsNoTracking()
            .Where(c => c.Estado == EstadoCartao.PendenteRegistro)
            .OrderBy(c => c.CriadoEm)
            .Select(c => c.Id)
            .Take(lote)
            .ToListAsync(cancellationToken);

    public async Task<decimal> SomarComprasALancarAsync(CartaoId cartaoId, CancellationToken cancellationToken) =>
        await (
            from compra in contexto.ComprasCartao
            join fatura in contexto.Faturas on compra.FaturaId equals fatura.Id
            where compra.CartaoId == cartaoId
                && fatura.LiberadaEm == null
                && !contexto.LancamentosFatura.Any(l => l.CompraId == compra.Id && l.Tipo == TipoLancamentoFatura.Compra)
            select (decimal?)compra.Valor)
            .SumAsync(cancellationToken) ?? 0.00m;
}
