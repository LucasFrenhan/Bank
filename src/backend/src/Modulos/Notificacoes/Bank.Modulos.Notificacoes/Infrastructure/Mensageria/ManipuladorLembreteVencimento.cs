using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Manipulador do consumidor <c>notificacoes-lembretes-vencimento</c> (specs/028-notificacoes-clientes, research R3): lê
/// <c>cartoes.lembrete-vencimento-gerado</c> v1 e chama <see cref="INotificadorLembreteVencimento"/>.
/// </summary>
internal sealed class ManipuladorLembreteVencimento(INotificadorLembreteVencimento notificador) : ManipuladorDeEvento<NotificacaoFatura>
{
    public override string TipoEvento => LembreteVencimentoGeradoV1.Tipo;

    protected override LeituraMensagem<NotificacaoFatura> LerConteudo(MensagemDeEvento mensagem) => LeitorLembreteVencimento.Ler(mensagem);

    protected override Task ProcessarAsync(NotificacaoFatura conteudo, CancellationToken cancellationToken) =>
        notificador.NotificarAsync(conteudo, cancellationToken);
}
