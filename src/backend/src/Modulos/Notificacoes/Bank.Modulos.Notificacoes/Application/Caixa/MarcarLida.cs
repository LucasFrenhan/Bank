using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Notificacoes.Application.Retencao;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Notificacoes.Application.Caixa;

/// <summary>Identificador como chega da rota (texto); inválido vira erro no campo.</summary>
internal sealed record MarcarLidaComando(UsuarioId UsuarioId, string? NotificacaoId);

/// <summary>
/// Marca uma notificação do usuário como lida; repetir preserva a primeira data (specs/028-notificacoes-clientes, FR-018,
/// FR-020). Devolve a notificação com a localização da fatura (specs/029-notificacoes-frontend, R2).
/// </summary>
internal sealed class MarcarLida(ICaixaNotificacoes caixa, LocalizacaoRecursos localizacao, IOptions<NotificacoesOptions> opcoes, TimeProvider relogio)
{
    public const string CampoIdentificador = "notificacaoId";

    public async Task<Resultado<NotificacaoLocalizada>> ExecutarAsync(MarcarLidaComando comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var id = Entradas.LerIdentificador(comando.NotificacaoId, CampoIdentificador);
        if (!id.Sucesso)
        {
            return Resultado.Falha<NotificacaoLocalizada>(id.Erros);
        }

        var agora = relogio.AgoraEmMicrossegundos();
        var notificacao = await caixa.ObterDoUsuarioAsync(NotificacaoClienteId.De(id.Valor), comando.UsuarioId, opcoes.Value.Corte(agora), cancellationToken);
        if (notificacao is null)
        {
            return Resultado.Falha<NotificacaoLocalizada>(ErrosNotificacoes.NaoEncontrada);
        }

        if (notificacao.LidaEm is null)
        {
            notificacao.MarcarLida(agora);
            await caixa.SalvarAsync(cancellationToken);
        }

        return Resultado.Ok((await localizacao.LocalizarAsync(comando.UsuarioId, [notificacao], cancellationToken))[0]);
    }
}
