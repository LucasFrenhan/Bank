using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Manipulador do consumidor <c>notificacoes-faturas-liberadas</c> (specs/028-notificacoes-clientes, research R3): lê
/// <c>cartoes.fatura-liberada</c> v1 e chama <see cref="INotificadorFaturaLiberada"/>.
/// </summary>
internal sealed class ManipuladorFaturaLiberada(INotificadorFaturaLiberada notificador) : ManipuladorDeEvento<NotificacaoFatura>
{
    public override string TipoEvento => FaturaLiberadaV1.Tipo;

    protected override LeituraMensagem<NotificacaoFatura> LerConteudo(MensagemDeEvento mensagem) => LeitorFaturaLiberada.Ler(mensagem);

    protected override Task ProcessarAsync(NotificacaoFatura conteudo, CancellationToken cancellationToken) =>
        notificador.NotificarAsync(conteudo, cancellationToken);
}
