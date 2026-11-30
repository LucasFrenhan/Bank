using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Manipulador do consumidor <c>notificacoes-cobrancas</c> (specs/023-modulo-notificacoes, research R6): lê
/// <c>cobranca.paga</c> v1 com <see cref="LeitorCobrancaPaga"/> e chama <see cref="INotificadorCobranca"/>.
/// </summary>
internal sealed class ManipuladorCobrancaPaga(INotificadorCobranca notificador)
    : ManipuladorDeEvento<NotificacaoCobranca>
{
    public override string TipoEvento => CobrancaPagaV1.Tipo;

    protected override LeituraMensagem<NotificacaoCobranca> LerConteudo(MensagemDeEvento mensagem) =>
        LeitorCobrancaPaga.Ler(mensagem);

    protected override Task ProcessarAsync(NotificacaoCobranca conteudo, CancellationToken cancellationToken) =>
        notificador.NotificarAsync(conteudo, cancellationToken);
}
