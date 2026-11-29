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

    public MetricasCartoes(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(NomeMeter);
        _emitidos = meter.CreateCounter<long>("bank.cartoes.emitidos", "{cartao}", "Cartões emitidos, por bandeira.");
        _autorizacoes = meter.CreateCounter<long>("bank.cobrancas.autorizacoes", "{autorizacao}", "Decisões da bandeira, por resultado e bandeira.");
        _faturasPagas = meter.CreateCounter<long>("bank.faturas.pagamentos", "{fatura}", "Faturas pagas, em dia ou vencidas.");
    }

    public void RegistrarEmitido(string codigoBandeira) => _emitidos.Add(1, Tag("bandeira", codigoBandeira));

    public void RegistrarAutorizacao(AutorizacaoCartao autorizacao)
    {
        ArgumentNullException.ThrowIfNull(autorizacao);

        var resultado = autorizacao.Motivo is { } motivo ? AutorizadorBandeira.ErroDe(motivo).Codigo : "aprovada";
        _autorizacoes.Add(1, Tag("resultado", resultado), Tag("bandeira", autorizacao.CodigoBandeira ?? "nenhuma"));
    }

    public void RegistrarFaturaPaga(bool vencida) => _faturasPagas.Add(1, Tag("vencida", vencida));

    private static KeyValuePair<string, object?> Tag(string nome, object valor) => new(nome, valor);
}
