namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Nomes dos consumidores de Notificações (<c>eventos_processados.nome_consumidor</c>), usados como chave dos
/// manipuladores keyed (specs/023-modulo-notificacoes, research R6). A topologia mantém os próprios literais; um teste
/// compara as duas listas.
/// </summary>
internal static class NomesConsumidores
{
    public const string Transferencias = "notificacoes-transferencias";

    public const string Cobrancas = "notificacoes-cobrancas";
}
