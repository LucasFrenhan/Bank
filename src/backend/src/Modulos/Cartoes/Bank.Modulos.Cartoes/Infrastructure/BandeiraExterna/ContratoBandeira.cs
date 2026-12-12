using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;

/// <summary>
/// Corpos do contrato HTTP v1 da bandeira (specs/025-bandeira-externa, contracts/bandeira-api.md), conferidos pelos
/// exemplos compartilhados (R13). Só a Infrastructure os conhece; a Application usa <c>IBandeira</c>.
/// </summary>
internal static class ContratoBandeira
{
    public const string Moeda = "BRL";
    public const string CabecalhoChave = "X-Api-Key";
    public const string CabecalhoIdempotencia = "Idempotency-Key";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new DecimalComDuasCasas() },
    };

    public sealed record RegistroRequisicao(
        string Numero, string Rede, string Validade, decimal LimiteTotal, decimal LimiteUtilizado, string Moeda, IReadOnlyList<Guid> FaturasEmAtraso)
    {
        public override string ToString() => $"RegistroRequisicao {{ Rede = {Rede}, LimiteTotal = {LimiteTotal} }}";
    }

    public sealed record AutorizacaoRequisicao(string Numero, string Validade, decimal Valor, string Moeda, string Estabelecimento, int Parcelas)
    {
        public override string ToString() => $"AutorizacaoRequisicao {{ Valor = {Valor}, Parcelas = {Parcelas} }}";
    }

    public sealed record PagamentoFaturaRequisicao(Guid FaturaId, decimal Valor, string Moeda);

    public sealed record InadimplenciaRequisicao(Guid FaturaId);

    public sealed record LimiteResposta(decimal Total, decimal Disponivel, string Moeda, long Versao);

    public sealed record CartaoResposta(Guid CartaoId, string Rede, string UltimosDigitos, string Estado, bool Inadimplente, LimiteResposta Limite);

    public sealed record AutorizacaoResposta(
        Guid AutorizacaoId, string Resultado, string? CodigoAutorizacao, DateTimeOffset? ReservadaAte, string? Motivo, Guid? CartaoId, LimiteResposta? Limite);

    public sealed record ConfirmacaoResposta(Guid AutorizacaoId, string Estado, bool Tardia, LimiteResposta Limite);

    public sealed record PagamentoFaturaResposta(Guid FaturaId, bool Repetido, bool Inadimplente, LimiteResposta Limite);

    public sealed record InadimplenciaResposta(Guid FaturaId, string Efeito, bool Inadimplente, LimiteResposta Limite);

    public sealed record ProblemaResposta(string? Type, string? Title, int? Status);

    public sealed record EstornoResposta(Guid EstornoId, Guid AutorizacaoId, string Situacao);

    public sealed record AvisoEstornoResposta(
        Guid AvisoId, string Tipo, Guid EstornoId, Guid AutorizacaoId, string Origem, string? Motivo, DateTimeOffset DecididoEm);

    public sealed record AvisosEstornoResposta(IReadOnlyList<AvisoEstornoResposta> Avisos);

    public sealed record LiberacaoRequisicao(Guid LiberacaoId, decimal Valor, string Moeda);

    public sealed record LiberacaoResposta(Guid LiberacaoId, bool Repetida, LimiteResposta Limite);

    /// <summary>Valores monetários sempre com 2 casas no JSON (<c>1500.00</c>), como o contrato pede.</summary>
    private sealed class DecimalComDuasCasas : JsonConverter<decimal>
    {
        public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDecimal();

        public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            writer.WriteRawValue(decimal.Round(value, 2).ToString("F2", CultureInfo.InvariantCulture));
        }
    }
}
