using Bank.SharedKernel.Aplicacao;
using RabbitMQ.Client;

namespace Bank.SharedKernel.Mensageria.Transporte;

/// <summary>
/// Adaptador de uma entrega do RabbitMQ para a <see cref="MensagemDeEvento"/> do Shared Kernel
/// (specs/023-modulo-notificacoes, research R4): <c>type</c>, <c>message-id</c> e o cabeçalho <c>versao</c>, lido
/// como os leitores liam antes, e o corpo sem cópia.
/// </summary>
internal static class MensagemRabbitMq
{
    public static MensagemDeEvento De(ReadOnlyMemory<byte> corpo, IReadOnlyBasicProperties propriedades)
    {
        ArgumentNullException.ThrowIfNull(propriedades);

        return new MensagemDeEvento(
            propriedades.Type,
            propriedades.MessageId,
            CabecalhosMensagem.LerInteiro(propriedades.Headers, CabecalhosMensagem.Versao),
            corpo);
    }
}
