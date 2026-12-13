using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Manipulador do consumidor <c>notificacoes-cobrancas-emitidas</c> (specs/028-notificacoes-clientes, research R3): lê
/// <c>cobranca.emitida</c> v1 com <see cref="LeitorCobrancaEmitida"/> e chama <see cref="INotificadorCobrancaEmitida"/>.
/// </summary>
internal sealed class ManipuladorCobrancaEmitida(INotificadorCobrancaEmitida notificador) : ManipuladorDeEvento<NotificacaoCobrancaEmitida>
{
    public override string TipoEvento => CobrancaEmitidaV1.Tipo;

    protected override LeituraMensagem<NotificacaoCobrancaEmitida> LerConteudo(MensagemDeEvento mensagem) => LeitorCobrancaEmitida.Ler(mensagem);

    protected override Task ProcessarAsync(NotificacaoCobrancaEmitida conteudo, CancellationToken cancellationToken) =>
        notificador.NotificarAsync(conteudo, cancellationToken);
}
