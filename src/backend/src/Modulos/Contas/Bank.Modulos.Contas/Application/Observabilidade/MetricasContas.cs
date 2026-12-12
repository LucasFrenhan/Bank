using System.Diagnostics.Metrics;

namespace Bank.Modulos.Contas.Application.Observabilidade;

/// <summary>
/// Métricas de Contas (constituição, Princípio VI; specs/027-pagamento-parcial-estorno, R10). As tags nunca carregam
/// dados pessoais.
/// </summary>
internal sealed class MetricasContas
{
    public const string NomeMeter = "Bank.Contas";

    private readonly Counter<long> _dividas;

    public MetricasContas(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(NomeMeter);
        _dividas = meter.CreateCounter<long>(
            "bank.contas.dividas", "{evento}", "Dívidas de carteira registradas, pagas em parte ou quitadas (specs/027-pagamento-parcial-estorno, R10).");
    }

    public void DividaRegistrada() => _dividas.Add(1, new KeyValuePair<string, object?>("evento", "registrada"));

    public void DividaPaga(bool quitada) => _dividas.Add(1, new KeyValuePair<string, object?>("evento", quitada ? "quitada" : "paga-em-parte"));
}
