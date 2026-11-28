using Bank.Modulos.Identidade.Domain.Sessoes;
using Bank.Modulos.Identidade.Domain.Usuarios;

namespace Bank.Modulos.Identidade.Application.Abstracoes;

/// <summary>Token de acesso emitido no login ou na renovação.</summary>
internal sealed record TokenEmitido(string Token, int ExpiraEmSegundos);

/// <summary>
/// Emissão do token de acesso (JWT — research R4; claim <c>sid</c> da specs/016-sessao-refresh-token, R5). A carteira do
/// titular vem da porta <c>ICarteiraDoTitular</c>, implementada fora do módulo (specs/018-modulo-identidade, R5).
/// </summary>
internal interface IEmissorToken
{
    TokenEmitido Emitir(Usuario usuario, Guid carteiraId, SessaoId sessaoId);
}
