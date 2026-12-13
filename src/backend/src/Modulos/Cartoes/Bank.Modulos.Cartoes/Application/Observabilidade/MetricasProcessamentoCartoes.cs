using System.Diagnostics.Metrics;

namespace Bank.Modulos.Cartoes.Application.Observabilidade;

/// <summary>
/// Métricas da rotina diária de Cartões (specs/014-cartao-credito-cobrancas, FR-037; specs/021-modulo-cartoes, research
/// R11): mesmo medidor e mesmos instrumentos de <c>MetricasProcessamentoRecebiveis</c> (módulo Cobranças), com nomes, unidades e descrições
/// iguais, para o <see cref="Meter"/> devolver o mesmo instrumento aos dois lados.
/// </summary>
internal sealed class MetricasProcessamentoCartoes
{
    public const string NomeMeter = "Bank.Processamento";
    public const string EtapaLancamento = "lancamento";

    private readonly Counter<long> _execucoes;
    private readonly Counter<long> _comprasLancadas;
    private readonly Counter<long> _faturasLiberadas;
    private readonly Counter<long> _falhas;
    private readonly Histogram<double> _duracao;
    private readonly Counter<long> _lembretes;

    public MetricasProcessamentoCartoes(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(NomeMeter);
        _execucoes = meter.CreateCounter<long>("bank.processamento.execucoes", "{execucao}", "Rodadas com trabalho, por resultado.");
        _comprasLancadas = meter.CreateCounter<long>("bank.processamento.compras_lancadas", "{compra}", "Compras lançadas em fatura.");
        _faturasLiberadas = meter.CreateCounter<long>("bank.processamento.faturas_liberadas", "{fatura}", "Faturas liberadas para pagamento.");
        _falhas = meter.CreateCounter<long>("bank.processamento.falhas", "{item}", "Itens que falharam, por etapa.");
        _duracao = meter.CreateHistogram<double>("bank.processamento.duracao", "s", "Duração das rodadas com trabalho.");
        _lembretes = meter.CreateCounter<long>(
            "bank.cartoes.lembretes-vencimento", "{lembrete}", "Lembretes de fatura perto do vencimento gerados (specs/028-notificacoes-clientes).");
    }

    public void RegistrarLancamentos(int compras, int faturasLiberadas)
    {
        _comprasLancadas.Add(compras);
        _faturasLiberadas.Add(faturasLiberadas);
    }

    public void RegistrarLembretes(int quantidade)
    {
        if (quantidade > 0)
        {
            _lembretes.Add(quantidade);
        }
    }

    public void RegistrarFalha() => _falhas.Add(1, new KeyValuePair<string, object?>("etapa", EtapaLancamento));

    public void RegistrarExecucao(bool comFalhas, TimeSpan duracao)
    {
        _execucoes.Add(1, new KeyValuePair<string, object?>("resultado", comFalhas ? "com-falhas" : "concluida"));
        _duracao.Record(duracao.TotalSeconds);
    }
}
