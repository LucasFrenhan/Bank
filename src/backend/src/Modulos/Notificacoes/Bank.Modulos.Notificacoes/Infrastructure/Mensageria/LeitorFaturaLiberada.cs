using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>Leitor de <c>cartoes.fatura-liberada</c> v1.</summary>
internal static class LeitorFaturaLiberada
{
    public static LeituraMensagem<NotificacaoFatura> Ler(MensagemDeEvento mensagem) =>
        LeitorEventoFatura.Ler(mensagem, FaturaLiberadaV1.Tipo, FaturaLiberadaV1.VersaoAtual);
}
