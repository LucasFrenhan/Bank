using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cartoes.Application.Processamento;

/// <summary>
/// Eventos públicos de fatura para o titular (specs/028-notificacoes-clientes, contracts/eventos.md §2 e §3): saem do
/// módulo pelo outbox, ao contrário dos eventos para a bandeira, que são internos. Só os 4 últimos dígitos do cartão.
/// </summary>
internal static class EventosFaturaCliente
{
    /// <summary><c>cartoes.fatura-liberada</c> v1, com o total a pagar da fatura liberada.</summary>
    public static EventoDeIntegracao FaturaLiberada(Cartao cartao, Fatura fatura, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        ArgumentNullException.ThrowIfNull(fatura);
        var id = EventoId.Novo(agora);
        var payload = new FaturaLiberadaV1(
            id.Valor, fatura.Id.Valor, cartao.Id.Valor, cartao.UsuarioId.Valor, cartao.UltimosDigitos, fatura.Competencia, fatura.Total, fatura.Vencimento, agora);
        return new EventoDeIntegracao(id, FaturaLiberadaV1.Tipo, FaturaLiberadaV1.VersaoAtual, payload.Serializar(), agora);
    }

    /// <summary><c>cartoes.lembrete-vencimento-gerado</c> v1, com o total da fatura no momento do lembrete.</summary>
    public static EventoDeIntegracao LembreteVencimento(Cartao cartao, Fatura fatura, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        ArgumentNullException.ThrowIfNull(fatura);
        var id = EventoId.Novo(agora);
        var payload = new LembreteVencimentoGeradoV1(
            id.Valor, fatura.Id.Valor, cartao.Id.Valor, cartao.UsuarioId.Valor, cartao.UltimosDigitos, fatura.Competencia, fatura.Total, fatura.Vencimento, agora);
        return new EventoDeIntegracao(id, LembreteVencimentoGeradoV1.Tipo, LembreteVencimentoGeradoV1.VersaoAtual, payload.Serializar(), agora);
    }
}
