using System.Globalization;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Calendario;

namespace Bank.Modulos.Cartoes.Application.Cartoes;

/// <summary>
/// Bandeiras do catálogo em memória, sem acesso ao banco (specs/021-modulo-cartoes, FR-010; research R8), e se o usuário
/// tem cartão ativo (specs/028-notificacoes-clientes, R5) e onde as faturas abrem (specs/029-notificacoes-frontend, R2).
/// </summary>
internal sealed class ConsultasCartoes(ICartaoRepositorio cartoes, IFaturaConsultas consultasFaturas, CalendarioBrasilia calendario, TimeProvider relogio) : IConsultasCartoes
{
    public BandeiraResposta? ObterBandeira(string codigo) =>
        Bandeira.DeCodigo(codigo) is { } bandeira ? new BandeiraResposta(bandeira.Codigo, bandeira.Nome) : null;

    public async Task<bool> PossuiCartaoAtivoAsync(UsuarioId usuarioId, CancellationToken cancellationToken)
    {
        var cartao = await cartoes.ObterDoUsuarioAsync(usuarioId, cancellationToken);
        return cartao is { Estado: EstadoCartao.Ativo } && !cartao.Validade.EstaVencida(calendario.Hoje(relogio.GetUtcNow()).Data);
    }

    public async Task<IReadOnlyDictionary<ReferenciaFatura, LocalizacaoFatura>> LocalizarFaturasAsync(
        UsuarioId titular, IReadOnlyCollection<ReferenciaFatura> faturas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(faturas);
        if (faturas.Count == 0)
        {
            return new Dictionary<ReferenciaFatura, LocalizacaoFatura>();
        }

        var posicoes = await consultasFaturas.LocalizarAsync(titular, [.. faturas.Select(f => FaturaId.De(f.Valor)).Distinct()], cancellationToken);
        return posicoes.ToDictionary(
            p => ReferenciaFatura.De(p.Fatura.Valor),
            p => new LocalizacaoFatura(ReferenciaFatura.De(p.Fatura.Valor), p.Competencia.ToString("yyyy-MM", CultureInfo.InvariantCulture), p.Sequencia));
    }
}
