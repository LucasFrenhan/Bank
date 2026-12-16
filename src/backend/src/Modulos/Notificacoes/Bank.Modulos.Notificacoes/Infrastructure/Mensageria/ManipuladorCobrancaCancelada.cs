using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Manipulador do consumidor <c>notificacoes-cobrancas-canceladas</c> (specs/030-cobrancas-recebidas, contracts/eventos.md
/// §4): lê <c>cobranca.cancelada</c> v1 com <see cref="LeitorEventoCobranca"/> e chama <see cref="INotificadorCobrancaCancelada"/>.
/// </summary>
internal sealed class ManipuladorCobrancaCancelada(INotificadorCobrancaCancelada notificador) : ManipuladorDeEvento<NotificacaoEncerramentoCobranca>
{
    public override string TipoEvento => CobrancaCanceladaV1.Tipo;

    protected override LeituraMensagem<NotificacaoEncerramentoCobranca> LerConteudo(MensagemDeEvento mensagem) =>
        LeitorEventoCobranca.Ler(mensagem, LeitorEventoCobranca.Cancelada);

    protected override Task ProcessarAsync(NotificacaoEncerramentoCobranca conteudo, CancellationToken cancellationToken) =>
        notificador.NotificarAsync(conteudo, cancellationToken);
}
