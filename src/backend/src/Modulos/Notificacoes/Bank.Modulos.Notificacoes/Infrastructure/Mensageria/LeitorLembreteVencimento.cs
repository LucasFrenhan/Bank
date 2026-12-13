using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>Leitor de <c>cartoes.lembrete-vencimento-gerado</c> v1.</summary>
internal static class LeitorLembreteVencimento
{
    public static LeituraMensagem<NotificacaoFatura> Ler(MensagemDeEvento mensagem) =>
        LeitorEventoFatura.Ler(mensagem, LembreteVencimentoGeradoV1.Tipo, LembreteVencimentoGeradoV1.VersaoAtual);
}
