using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.SharedKernel.Infrastructure.Mensageria;

/// <summary>
/// Inscrição de um consumidor pelo módulo dono da fila (specs/024-remover-nucleo-antigo, research R4;
/// contracts/assinatura-de-eventos.md). A mensageria lê as assinaturas registradas e verifica, na partida do Worker, que
/// cada uma tem o seu manipulador.
/// </summary>
public static class EntradaDeEventosRegistro
{
    /// <summary>
    /// Registra <typeparamref name="TManipulador"/> como <see cref="IManipuladorDeEventos"/> keyed scoped (chave =
    /// <see cref="AssinaturaDeEventos.NomeConsumidor"/>) e a assinatura como singleton.
    /// </summary>
    public static IServiceCollection AddEntradaDeEventos<TManipulador>(this IServiceCollection servicos, AssinaturaDeEventos assinatura)
        where TManipulador : class, IManipuladorDeEventos
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(assinatura);

        servicos.AddKeyedScoped<IManipuladorDeEventos, TManipulador>(assinatura.NomeConsumidor);
        servicos.AddSingleton(assinatura);
        return servicos;
    }
}
