using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Retencao;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Notificacoes.Application.Caixa;

/// <summary>Marca como lidas todas as não lidas do usuário dentro da retenção (specs/028-notificacoes-clientes, FR-019).</summary>
internal sealed class MarcarTodasLidas(ICaixaNotificacoes caixa, IOptions<NotificacoesOptions> opcoes, TimeProvider relogio)
{
    public Task<int> ExecutarAsync(UsuarioId usuario, CancellationToken cancellationToken)
    {
        var agora = relogio.AgoraEmMicrossegundos();
        return caixa.MarcarTodasLidasAsync(usuario, agora, opcoes.Value.Corte(agora), cancellationToken);
    }
}
