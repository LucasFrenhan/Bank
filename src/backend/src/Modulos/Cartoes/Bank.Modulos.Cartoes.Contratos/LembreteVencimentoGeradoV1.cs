using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Payload do evento <c>cartoes.lembrete-vencimento-gerado</c> v1: o lembrete de vencimento próximo foi gerado, uma vez por
/// fatura liberada e não paga, a <c>AntecedenciaLembreteDias</c> dias corridos do vencimento ou menos.
/// Só os 4 últimos dígitos do cartão (constituição, Princípio VI); todo valor com a moeda (Princípio IV). Cartões é dono do
/// formato e publica pelo outbox; o leitor de Notificações o usa daqui. Identificadores como <see cref="Guid"/>; a ordem
/// das propriedades é a do contrato (specs/028-notificacoes-clientes, contracts/eventos.md).
/// </summary>
public sealed partial record LembreteVencimentoGeradoV1
{
    /// <summary>Tipo da mensagem no outbox, na routing key e no cabeçalho <c>type</c>.</summary>
    public const string Tipo = "cartoes.lembrete-vencimento-gerado";

    /// <summary>Versão do schema (a propriedade <see cref="Versao"/> ocupa o nome).</summary>
    public const int VersaoAtual = 1;

    /// <summary>Valor fixo do campo <c>tipoEvento</c>.</summary>
    public const string TipoEventoValor = "LembreteVencimentoGerado";

    /// <summary>Única moeda hoje (ISO 4217).</summary>
    public const string MoedaBrl = "BRL";

    public LembreteVencimentoGeradoV1(
        Guid eventoId,
        Guid faturaId,
        Guid cartaoId,
        Guid titularUsuarioId,
        string ultimosDigitosCartao,
        DateOnly competencia,
        decimal valor,
        DateOnly vencimento,
        DateTimeOffset ocorridoEm)
    {
        if (ultimosDigitosCartao is null || !QuatroDigitos().IsMatch(ultimosDigitosCartao))
        {
            throw new ArgumentException("Informe exatamente os 4 últimos dígitos do cartão.", nameof(ultimosDigitosCartao));
        }

        (EventoId, FaturaId, CartaoId, TitularUsuarioId, UltimosDigitosCartao, Valor, Vencimento, OcorridoEm) =
            (eventoId, faturaId, cartaoId, titularUsuarioId, ultimosDigitosCartao, valor, vencimento, ocorridoEm);
        Competencia = competencia.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    }

    /// <summary>camelCase, UTF-8 (mesmos padrões dos outros eventos).</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);

    public Guid EventoId { get; }

    public string TipoEvento { get; } = TipoEventoValor;

    public int Versao { get; } = VersaoAtual;

    public Guid FaturaId { get; }

    public Guid CartaoId { get; }

    public Guid TitularUsuarioId { get; }

    /// <summary>Exatamente 4 dígitos, validados no construtor.</summary>
    public string UltimosDigitosCartao { get; }

    /// <summary>Mês da fatura, <c>yyyy-MM</c>.</summary>
    public string Competencia { get; }

    /// <summary>Total da fatura no momento do lembrete.</summary>
    public decimal Valor { get; }

    public string Moeda { get; } = MoedaBrl;

    /// <summary>Data de vencimento, <c>yyyy-MM-dd</c>.</summary>
    public DateOnly Vencimento { get; }

    public DateTimeOffset OcorridoEm { get; }

    public string Serializar() => JsonSerializer.Serialize(this, Json);

    [GeneratedRegex("^[0-9]{4}$")]
    private static partial Regex QuatroDigitos();
}
