using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Transferencias.Contratos;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Manipulador do consumidor <c>notificacoes-transferencias</c> (specs/023-modulo-notificacoes, research R6): lê
/// <c>transferencia.concluida</c> v1 com <see cref="LeitorTransferenciaConcluida"/> e chama
/// <see cref="INotificadorTransferencia"/>.
/// </summary>
internal sealed class ManipuladorTransferenciaConcluida(INotificadorTransferencia notificador)
    : ManipuladorDeEvento<NotificacaoTransferencia>
{
    public override string TipoEvento => TransferenciaConcluidaV1.Tipo;

    protected override LeituraMensagem<NotificacaoTransferencia> LerConteudo(MensagemDeEvento mensagem) =>
        LeitorTransferenciaConcluida.Ler(mensagem);

    protected override Task ProcessarAsync(NotificacaoTransferencia conteudo, CancellationToken cancellationToken) =>
        notificador.NotificarAsync(conteudo, cancellationToken);
}
