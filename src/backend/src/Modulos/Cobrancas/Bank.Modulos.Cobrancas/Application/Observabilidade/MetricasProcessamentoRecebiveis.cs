using System.Diagnostics.Metrics;

namespace Bank.Modulos.Cobrancas.Application.Observabilidade;

/// <summary>
/// Métricas da rotina diária de recebíveis (specs/014-cartao-credito-cobrancas, FR-037; plan, Observabilidade). Os
/// instrumentos de lançamento e liberação de faturas são de <c>MetricasProcessamentoCartoes</c>, no módulo Cartões
/// (specs/021-modulo-cartoes, research R11). No módulo Cobranças desde a specs/022-modulo-cobrancas (research R10, R11).
/// A expiração de cobranças usa o mesmo medidor (specs/030-cobrancas-recebidas, R8).
/// </summary>
internal sealed class MetricasProcessamentoRecebiveis
{
    public const string NomeMeter = "Bank.Processamento";
    public const string EtapaLiquidacao = "liquidacao";
    public const string EtapaExpiracao = "expiracao";

    private readonly Counter<long> _execucoes;
    private readonly Counter<long> _recebiveisLiquidados;
    private readonly Counter<long> _cobrancasExpiradas;
    private readonly Counter<long> _falhas;
    private readonly Histogram<double> _duracao;

    public MetricasProcessamentoRecebiveis(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(NomeMeter);
        _execucoes = meter.CreateCounter<long>("bank.processamento.execucoes", "{execucao}", "Rodadas com trabalho, por resultado.");
        _recebiveisLiquidados = meter.CreateCounter<long>("bank.processamento.recebiveis_liquidados", "{recebivel}", "Recebíveis creditados ao lojista.");
        _cobrancasExpiradas = meter.CreateCounter<long>("bank.cobrancas.expiradas", "{cobranca}", "Cobranças expiradas sem resposta da destinatária (specs/030-cobrancas-recebidas).");
        _falhas = meter.CreateCounter<long>("bank.processamento.falhas", "{item}", "Itens que falharam, por etapa.");
        _duracao = meter.CreateHistogram<double>("bank.processamento.duracao", "s", "Duração das rodadas com trabalho.");
    }

    public void RegistrarLiquidado() => _recebiveisLiquidados.Add(1);

    public void RegistrarCobrancaExpirada() => _cobrancasExpiradas.Add(1);

    public void RegistrarFalha(string etapa) => _falhas.Add(1, new KeyValuePair<string, object?>("etapa", etapa));

    public void RegistrarExecucao(bool comFalhas, TimeSpan duracao)
    {
        _execucoes.Add(1, new KeyValuePair<string, object?>("resultado", comFalhas ? "com-falhas" : "concluida"));
        _duracao.Record(duracao.TotalSeconds);
    }
}
