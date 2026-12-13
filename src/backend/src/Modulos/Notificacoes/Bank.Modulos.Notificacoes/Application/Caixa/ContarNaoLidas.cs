using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Retencao;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Notificacoes.Application.Caixa;

/// <summary>Contagem do sino: não lidas do usuário dentro da retenção (specs/028-notificacoes-clientes, FR-017).</summary>
internal sealed class ContarNaoLidas(ICaixaNotificacoes caixa, IOptions<NotificacoesOptions> opcoes, TimeProvider relogio)
{
    public Task<int> ExecutarAsync(UsuarioId usuario, CancellationToken cancellationToken) =>
        caixa.ContarNaoLidasAsync(usuario, opcoes.Value.Corte(relogio.GetUtcNow()), cancellationToken);
}
