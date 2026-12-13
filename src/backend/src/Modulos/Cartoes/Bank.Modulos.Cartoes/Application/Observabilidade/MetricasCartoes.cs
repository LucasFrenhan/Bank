using System.Diagnostics.Metrics;
using Bank.Modulos.Cartoes.Contratos;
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
    private readonly Counter<long> _estornos;
    private readonly Counter<long> _estornosDesconhecidos;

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
        _estornos = meter.CreateCounter<long>(
            "bank.cartoes.estornos", "{estorno}", "Estornos de compra, por origem e resultado (specs/027-pagamento-parcial-estorno, R10).");
        _estornosDesconhecidos = meter.CreateCounter<long>(
            "bank.cartoes.estornos_desconhecidos", "{aviso}", "Avisos de estorno de autorização sem compra no Bank (specs/027-pagamento-parcial-estorno, R10, FR-021).");
    }

    public void RegistrarEmitido(string codigoBandeira) => _emitidos.Add(1, Tag("bandeira", codigoBandeira));

    /// <summary>Tag <c>origem</c> de bank.cobrancas.autorizacoes (specs/028-notificacoes-clientes, R10).</summary>
    public const string OrigemLink = "link";

    public const string OrigemAprovacao = "aprovacao";

    /// <param name="origem"><see cref="OrigemLink"/> (pagamento por link) ou <see cref="OrigemAprovacao"/> (cobrança direcionada).</param>
    public void RegistrarAutorizacao(AutorizacaoCartao autorizacao, string origem = OrigemLink)
    {
        ArgumentNullException.ThrowIfNull(autorizacao);

        RegistrarAutorizacao(autorizacao.Motivo, autorizacao.CodigoBandeira, origem);
    }

    /// <summary>Recusa local sem autorização gravada (sem cartão ou cartão vencido na aprovação; specs/028-notificacoes-clientes, R7).</summary>
    public void RegistrarAutorizacao(MotivoRecusa? motivo, string? codigoBandeira, string origem)
    {
        var resultado = motivo is { } m ? ErrosCartoes.De(m).Codigo : "aprovada";
        _autorizacoes.Add(1, Tag("resultado", resultado), Tag("bandeira", codigoBandeira ?? "nenhuma"), Tag("origem", origem));
    }

    /// <param name="operacao"><c>registrar</c>, <c>autorizar</c>, <c>confirmar</c>, <c>pagamento_fatura</c>, <c>inadimplencia</c>, <c>estorno</c>, <c>avisos_estorno</c>, <c>recebimento_aviso_estorno</c> ou <c>liberacao</c>.</param>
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

    /// <param name="origem"><c>cobrador</c> ou <c>bandeira</c>.</param>
    /// <param name="resultado"><c>solicitado</c>, <c>aprovado</c>, <c>aprovado-tardio</c>, <c>recusado</c> ou <c>expirado</c>.</param>
    public void RegistrarEstorno(string origem, string resultado) => _estornos.Add(1, Tag("origem", origem), Tag("resultado", resultado));

    public void RegistrarEstornoDesconhecido() => _estornosDesconhecidos.Add(1);

    private static KeyValuePair<string, object?> Tag(string nome, object valor) => new(nome, valor);
}
