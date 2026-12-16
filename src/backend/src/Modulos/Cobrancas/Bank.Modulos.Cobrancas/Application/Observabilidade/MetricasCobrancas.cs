using System.Diagnostics.Metrics;

namespace Bank.Modulos.Cobrancas.Application.Observabilidade;

/// <summary>
/// Métricas de cobranças e recebíveis (specs/014-cartao-credito-cobrancas, FR-037; specs/021-modulo-cartoes, research
/// R11): mesmo medidor de Cartões, com os nomes, unidades e descrições de antes da separação. As tags nunca carregam
/// dados pessoais nem de cartão.
/// </summary>
internal sealed class MetricasCobrancas
{
    public const string NomeMeter = "Bank.Cartoes";

    private readonly Counter<long> _cobrancasEmitidas;
    private readonly Counter<long> _cobrancasCanceladas;
    private readonly Counter<long> _cobrancasRecusadas;
    private readonly Counter<long> _recebiveisAntecipados;
    private readonly Counter<long> _estornosSolicitados;

    public MetricasCobrancas(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(NomeMeter);
        _cobrancasEmitidas = meter.CreateCounter<long>("bank.cobrancas.emitidas", "{cobranca}", "Cobranças emitidas.");
        _cobrancasCanceladas = meter.CreateCounter<long>("bank.cobrancas.canceladas", "{cobranca}", "Cobranças canceladas.");
        _cobrancasRecusadas = meter.CreateCounter<long>(
            "bank.cobrancas.recusadas", "{cobranca}", "Cobranças recusadas pela destinatária (specs/030-cobrancas-recebidas).");
        _recebiveisAntecipados = meter.CreateCounter<long>("bank.recebiveis.antecipados", "{recebivel}", "Recebíveis antecipados.");
        _estornosSolicitados = meter.CreateCounter<long>(
            "bank.cobrancas.estornos_solicitados", "{estorno}", "Estornos pedidos pelo cobrador, por efeito (specs/027-pagamento-parcial-estorno, R10).");
    }

    public void RegistrarCobrancaEmitida() => _cobrancasEmitidas.Add(1);

    public void RegistrarCobrancaCancelada() => _cobrancasCanceladas.Add(1);

    public void RegistrarCobrancaRecusada() => _cobrancasRecusadas.Add(1);

    public void RegistrarRecebivelAntecipado() => _recebiveisAntecipados.Add(1);

    /// <param name="suspenso">Recebível pendente suspenso (<c>efeito</c> = <c>suspensao</c>); senão débito na carteira.</param>
    public void RegistrarEstornoSolicitado(bool suspenso) =>
        _estornosSolicitados.Add(1, new KeyValuePair<string, object?>("efeito", suspenso ? "suspensao" : "debito"));
}
