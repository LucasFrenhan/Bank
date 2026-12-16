using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Manipulador do consumidor <c>notificacoes-cobrancas-expiradas</c> (specs/030-cobrancas-recebidas, contracts/eventos.md
/// §4): lê <c>cobranca.expirada</c> v1 com <see cref="LeitorEventoCobranca"/> e chama <see cref="INotificadorCobrancaExpirada"/>.
/// </summary>
internal sealed class ManipuladorCobrancaExpirada(INotificadorCobrancaExpirada notificador) : ManipuladorDeEvento<NotificacaoEncerramentoCobranca>
{
    public override string TipoEvento => CobrancaExpiradaV1.Tipo;

    protected override LeituraMensagem<NotificacaoEncerramentoCobranca> LerConteudo(MensagemDeEvento mensagem) =>
        LeitorEventoCobranca.Ler(mensagem, LeitorEventoCobranca.Expirada);

    protected override Task ProcessarAsync(NotificacaoEncerramentoCobranca conteudo, CancellationToken cancellationToken) =>
        notificador.NotificarAsync(conteudo, cancellationToken);
}
