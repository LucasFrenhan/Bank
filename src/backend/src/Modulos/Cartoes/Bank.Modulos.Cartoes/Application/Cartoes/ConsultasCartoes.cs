using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Calendario;

namespace Bank.Modulos.Cartoes.Application.Cartoes;

/// <summary>
/// Bandeiras do catálogo em memória, sem acesso ao banco (specs/021-modulo-cartoes, FR-010; research R8), e se o usuário
/// tem cartão ativo (specs/028-notificacoes-clientes, R5).
/// </summary>
internal sealed class ConsultasCartoes(ICartaoRepositorio cartoes, CalendarioBrasilia calendario, TimeProvider relogio) : IConsultasCartoes
{
    public BandeiraResposta? ObterBandeira(string codigo) =>
        Bandeira.DeCodigo(codigo) is { } bandeira ? new BandeiraResposta(bandeira.Codigo, bandeira.Nome) : null;

    public async Task<bool> PossuiCartaoAtivoAsync(UsuarioId usuarioId, CancellationToken cancellationToken)
    {
        var cartao = await cartoes.ObterDoUsuarioAsync(usuarioId, cancellationToken);
        return cartao is { Estado: EstadoCartao.Ativo } && !cartao.Validade.EstaVencida(calendario.Hoje(relogio.GetUtcNow()).Data);
    }
}
