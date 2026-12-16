using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Manipulador do consumidor <c>notificacoes-cobrancas-recusadas</c> (specs/030-cobrancas-recebidas, contracts/eventos.md
/// §4): lê <c>cobranca.recusada</c> v1 com <see cref="LeitorEventoCobranca"/> e chama <see cref="INotificadorCobrancaRecusada"/>.
/// </summary>
internal sealed class ManipuladorCobrancaRecusada(INotificadorCobrancaRecusada notificador) : ManipuladorDeEvento<NotificacaoEncerramentoCobranca>
{
    public override string TipoEvento => CobrancaRecusadaV1.Tipo;

    protected override LeituraMensagem<NotificacaoEncerramentoCobranca> LerConteudo(MensagemDeEvento mensagem) =>
        LeitorEventoCobranca.Ler(mensagem, LeitorEventoCobranca.Recusada);

    protected override Task ProcessarAsync(NotificacaoEncerramentoCobranca conteudo, CancellationToken cancellationToken) =>
        notificador.NotificarAsync(conteudo, cancellationToken);
}
