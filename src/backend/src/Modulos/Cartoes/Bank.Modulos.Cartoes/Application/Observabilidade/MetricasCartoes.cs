using System.Diagnostics.Metrics;
using Bank.Modulos.Cartoes.Domain;

namespace Bank.Modulos.Cartoes.Application.Observabilidade;

/// <summary>
/// Métricas de cartões, autorizações e faturas (specs/014-cartao-credito-cobrancas, FR-037). As de cobranças e
/// recebíveis são de <c>MetricasCobrancas</c> do módulo Cobranças, no mesmo medidor (specs/021-modulo-cartoes, research R11). As
/// tags nunca carregam dados pessoais nem de cartão.
/// </summary>
internal sealed class MetricasCartoes
{
    public const string NomeMeter = "Bank.Cartoes";

    private readonly Counter<long> _emitidos;
    private readonly Counter<long> _autorizacoes;
    private readonly Counter<long> _faturasPagas;
    private readonly Counter<long> _comprasParceladas;
    private readonly Histogram<double> _duracaoBandeira;

    public MetricasCartoes(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(NomeMeter);
        _emitidos = meter.CreateCounter<long>("bank.cartoes.emitidos", "{cartao}", "Cartões emitidos, por bandeira.");
        _autorizacoes = meter.CreateCounter<long>("bank.cobrancas.autorizacoes", "{autorizacao}", "Decisões da bandeira, por resultado e bandeira.");
        _faturasPagas = meter.CreateCounter<long>("bank.faturas.pagamentos", "{fatura}", "Faturas pagas, em dia ou vencidas.");
        _comprasParceladas = meter.CreateCounter<long>(
            "bank.cartoes.compras_parceladas", "{compra}", "Compras aprovadas, por quantidade de parcelas e com ou sem juros (specs/026-parcelamento-compras, R10).");
        _duracaoBandeira = meter.CreateHistogram<double>(
            "bank.cartoes.bandeira.duracao", "s", "Duração das chamadas à bandeira externa, por operação e resultado (specs/025-bandeira-externa, R12).");
    }

    public void RegistrarEmitido(string codigoBandeira) => _emitidos.Add(1, Tag("bandeira", codigoBandeira));

    public void RegistrarAutorizacao(AutorizacaoCartao autorizacao)
    {
        ArgumentNullException.ThrowIfNull(autorizacao);

        var resultado = autorizacao.Motivo is { } motivo ? Contratos.ErrosCartoes.De(motivo).Codigo : "aprovada";
        _autorizacoes.Add(1, Tag("resultado", resultado), Tag("bandeira", autorizacao.CodigoBandeira ?? "nenhuma"));
    }

    /// <param name="operacao"><c>registrar</c>, <c>autorizar</c>, <c>confirmar</c>, <c>pagamento_fatura</c> ou <c>inadimplencia</c>.</param>
    /// <param name="resultado"><c>sucesso</c>, <c>recusa</c> ou <c>indisponivel</c>.</param>
    public void RegistrarChamadaBandeira(string operacao, string resultado, TimeSpan duracao) =>
        _duracaoBandeira.Record(duracao.TotalSeconds, Tag("operacao", operacao), Tag("resultado", resultado));

    public void RegistrarCompra(PlanoParcelamento plano)
    {
        ArgumentNullException.ThrowIfNull(plano);
        _comprasParceladas.Add(1, Tag("parcelas", plano.Parcelas), Tag("com_juros", plano.ComJuros));
    }

    /// <param name="adiantada">Paga antes do fechamento: tag <c>tipo</c> = <c>adiantamento</c> (specs/026-parcelamento-compras).</param>
    /// <param name="parcial">Paga com menos que o total: <c>tipo</c> = <c>parcial</c> (specs/027-pagamento-parcial-estorno, R10); senão <c>total</c>.</param>
    public void RegistrarFaturaPaga(bool vencida, bool adiantada = false, bool parcial = false) =>
        _faturasPagas.Add(1, Tag("vencida", vencida), Tag("tipo", adiantada ? "adiantamento" : parcial ? "parcial" : "total"));

    private static KeyValuePair<string, object?> Tag(string nome, object valor) => new(nome, valor);
}
