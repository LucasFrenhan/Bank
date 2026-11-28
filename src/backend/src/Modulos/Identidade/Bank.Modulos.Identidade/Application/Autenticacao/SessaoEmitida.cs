using Bank.Modulos.Identidade.Application.Abstracoes;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Sessoes;
using Bank.Modulos.Identidade.Domain.Usuarios;

namespace Bank.Modulos.Identidade.Application.Autenticacao;

/// <summary>
/// Resultado do login e da renovação (specs/016-sessao-refresh-token; contracts/autenticacao-sessao-api.md): token de
/// acesso, a credencial nova (só para o cookie) e os prazos da sessão em segundos.
/// </summary>
internal sealed record SessaoEmitida(
    string Token,
    string TipoToken,
    int ExpiraEmSegundos,
    string Credencial,
    int CredencialExpiraEmSegundos,
    int SessaoExpiraPorInatividadeEmSegundos,
    int SessaoExpiraEmSegundos)
{
    public const string TipoBearer = "Bearer";

    internal static SessaoEmitida De(TokenEmitido token, CredencialGerada credencial, Sessao sessao, DateTimeOffset agora, LimitesSessao limites)
    {
        var prazoInatividade = sessao.PrazoInatividade(agora, limites);
        return new SessaoEmitida(
            token.Token,
            TipoBearer,
            token.ExpiraEmSegundos,
            credencial.Valor,
            prazoInatividade,
            prazoInatividade,
            sessao.PrazoAbsoluto(agora));
    }
}

/// <summary>Emite o token de acesso para a sessão.</summary>
internal static class EmissaoSessao
{
    /// <summary>
    /// Carteira do titular para a claim <c>carteira_id</c> (specs/018-modulo-identidade, research R5). Sem carteira é
    /// falha inesperada: nenhum token incompleto é emitido.
    /// </summary>
    public static async Task<Guid> CarteiraDoTitularAsync(ICarteiraDoTitular carteiras, UsuarioId usuarioId, CancellationToken cancellationToken) =>
        await carteiras.ObterCarteiraIdAsync(usuarioId, cancellationToken)
        ?? throw new InvalidOperationException("O usuário autenticado não tem carteira; o token não é emitido.");

    public static SessaoEmitida Emitir(
        IEmissorToken emissor, Usuario usuario, Guid carteiraId, CredencialGerada credencial, Sessao sessao, DateTimeOffset agora, LimitesSessao limites) =>
        SessaoEmitida.De(emissor.Emitir(usuario, carteiraId, sessao.Id), credencial, sessao, agora, limites);

    /// <summary>Hoje nenhuma duplicidade é esperada nas sessões: uma violação é falha inesperada (research R3).</summary>
    public static void ExigirSucesso(Bank.SharedKernel.Aplicacao.Confirmacao confirmacao)
    {
        if (!confirmacao.Sucesso)
        {
            throw new InvalidOperationException($"Violação de unicidade inesperada: {confirmacao.Restricao}.");
        }
    }
}
