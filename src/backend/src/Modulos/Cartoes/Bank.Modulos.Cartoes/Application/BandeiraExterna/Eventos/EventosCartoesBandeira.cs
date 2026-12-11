using System.Globalization;
using System.Text.Json;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos;

/// <summary>
/// Eventos de integração de Cartões para a bandeira (specs/025-bandeira-externa, R7; contracts/eventos-cartoes-bandeira.md):
/// gravados pelo outbox no commit da operação e consumidos pelo próprio módulo no Worker. Payload JSON camelCase, sem
/// dado sensível de cartão. Identificadores como <see cref="Guid"/> na fronteira.
/// </summary>
internal static class EventosCartoesBandeira
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public const string Moeda = "BRL";

    public static EventoDeIntegracao Integracao(SharedKernel.EventoId id, string tipo, int versao, object payload, DateTimeOffset ocorridoEm) =>
        new(id, tipo, versao, JsonSerializer.Serialize(payload, payload.GetType(), Json), ocorridoEm);
}

/// <summary><c>cartoes.compra-registrada</c> v1: compra aprovada gravada; a bandeira deve confirmar a reserva.</summary>
internal sealed record CompraRegistradaV1(
    Guid EventoId,
    Guid CartaoId,
    Guid CartaoBandeiraId,
    Guid AutorizacaoBandeiraId,
    decimal Valor,
    string Moeda,
    DateTimeOffset OcorridoEm)
{
    public const string Tipo = "cartoes.compra-registrada";
    public const int VersaoAtual = 1;

    public static EventoDeIntegracao Criar(Cartao cartao, AutorizacaoBandeiraId autorizacao, decimal valor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        var id = SharedKernel.EventoId.Novo(agora);
        var payload = new CompraRegistradaV1(
            id.Valor, cartao.Id.Valor, cartao.CartaoBandeiraId!.Value.Valor, autorizacao.Valor, valor, EventosCartoesBandeira.Moeda, agora);
        return EventosCartoesBandeira.Integracao(id, Tipo, VersaoAtual, payload, agora);
    }
}

/// <summary>
/// <c>cartoes.fatura-paga</c> v1: libera na bandeira o principal pago, sem juros; zero quando o pagamento só quitou juros
/// (specs/027-pagamento-parcial-estorno, FR-006, FR-007).
/// </summary>
internal sealed record FaturaPagaV1(
    Guid EventoId,
    Guid CartaoId,
    Guid CartaoBandeiraId,
    Guid FaturaId,
    string Competencia,
    decimal ValorLiberado,
    string Moeda,
    DateTimeOffset OcorridoEm)
{
    public const string Tipo = "cartoes.fatura-paga";
    public const int VersaoAtual = 1;

    public static EventoDeIntegracao Criar(Cartao cartao, Fatura fatura, decimal valorLiberado, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        ArgumentNullException.ThrowIfNull(fatura);
        var id = SharedKernel.EventoId.Novo(agora);
        var payload = new FaturaPagaV1(
            id.Valor, cartao.Id.Valor, cartao.CartaoBandeiraId!.Value.Valor, fatura.Id.Valor, fatura.Competencia.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            valorLiberado, EventosCartoesBandeira.Moeda, agora);
        return EventosCartoesBandeira.Integracao(id, Tipo, VersaoAtual, payload, agora);
    }
}

/// <summary><c>cartoes.fatura-vencida</c> v1: a bandeira marca a inadimplência do cartão.</summary>
internal sealed record FaturaVencidaV1(
    Guid EventoId,
    Guid CartaoId,
    Guid CartaoBandeiraId,
    Guid FaturaId,
    string Competencia,
    DateOnly Vencimento,
    DateTimeOffset OcorridoEm)
{
    public const string Tipo = "cartoes.fatura-vencida";
    public const int VersaoAtual = 1;

    public static EventoDeIntegracao Criar(CartaoBandeiraId cartaoBandeiraId, Fatura fatura, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(fatura);
        var id = SharedKernel.EventoId.Novo(agora);
        var payload = new FaturaVencidaV1(
            id.Valor, fatura.CartaoId.Valor, cartaoBandeiraId.Valor, fatura.Id.Valor, fatura.Competencia.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            fatura.Vencimento, agora);
        return EventosCartoesBandeira.Integracao(id, Tipo, VersaoAtual, payload, agora);
    }
}
