using Microsoft.Extensions.DependencyInjection;

namespace Bank.SharedKernel.Mensageria.Transporte;

/// <summary>
/// A coleção de serviços do host, guardada no registro da mensageria para a verificação de partida dos consumidores
/// (specs/024-remover-nucleo-antigo, research R4). É a mesma instância lida depois do <c>Build</c>, então inclui o que
/// os módulos registraram depois da mensageria. O contêiner não lista as chaves dos serviços keyed.
/// </summary>
internal sealed class ServicosRegistrados(IServiceCollection servicos)
{
    /// <summary>Nomes de consumidor com um <see cref="Bank.SharedKernel.Aplicacao.IManipuladorDeEventos"/> keyed registrado.</summary>
    public IReadOnlyList<string> ChavesDe(Type tipoServico) =>
        [.. servicos
            .Where(d => d.IsKeyedService && d.ServiceType == tipoServico && d.ServiceKey is string)
            .Select(d => (string)d.ServiceKey!)];
}
