using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Bank.Modulos.Cobrancas.Contratos;

/// <summary>
/// Payload do evento <c>cobranca.paga</c> v1 (specs/010-mensageria-rabbitmq, FR-012;
/// specs/014-cartao-credito-cobrancas, contracts/evento-cobranca-paga.md, que acrescentou o
/// <see cref="LojistaNome"/> opcional). Só os 4 últimos dígitos do cartão (constituição, Princípio VI). Cobranças é dono
/// do formato (specs/022-modulo-cobrancas, FR-012 a FR-014; research R3): publica pelo outbox e o leitor de Notificações
/// o usa daqui. Identificadores como <see cref="Guid"/>; a ordem das propriedades é a do contrato.
/// </summary>
public sealed partial record CobrancaPagaV1
{
    /// <summary>Tipo da mensagem no outbox, na routing key e no cabeçalho <c>type</c>.</summary>
    public const string Tipo = "cobranca.paga";

    /// <summary>Versão do schema (a propriedade <see cref="Versao"/> ocupa o nome).</summary>
    public const int VersaoAtual = 1;

    /// <summary>Valor fixo do campo <c>tipoEvento</c>.</summary>
    public const string TipoEventoValor = "CobrancaPaga";

    public CobrancaPagaV1(Guid eventoId, Guid cobrancaId, Guid lojistaUsuarioId, Guid pagadorUsuarioId, decimal valor, string ultimosDigitosCartao, DateTimeOffset ocorridoEm, string? lojistaNome = null)
    {
        if (!QuatroDigitos().IsMatch(ultimosDigitosCartao))
        {
            throw new ArgumentException("Informe exatamente os 4 últimos dígitos do cartão.", nameof(ultimosDigitosCartao));
        }

        (EventoId, CobrancaId, LojistaUsuarioId, PagadorUsuarioId, Valor, UltimosDigitosCartao, OcorridoEm, LojistaNome) =
            (eventoId, cobrancaId, lojistaUsuarioId, pagadorUsuarioId, valor, ultimosDigitosCartao, ocorridoEm, lojistaNome);
    }

    /// <summary>camelCase, UTF-8 (mesmos padrões dos outros eventos).</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);

    public Guid EventoId { get; }

    public string TipoEvento { get; } = TipoEventoValor;

    public int Versao { get; } = VersaoAtual;

    public Guid CobrancaId { get; }

    public Guid LojistaUsuarioId { get; }

    public Guid PagadorUsuarioId { get; }

    public decimal Valor { get; }

    /// <summary>Exatamente 4 dígitos, validados no construtor.</summary>
    public string UltimosDigitosCartao { get; }

    public DateTimeOffset OcorridoEm { get; }

    /// <summary>Opcional, para o texto da notificação do pagador (spec 014); omitido quando nulo.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LojistaNome { get; }

    public string Serializar() => JsonSerializer.Serialize(this, Json);

    [GeneratedRegex("^[0-9]{4}$")]
    private static partial Regex QuatroDigitos();
}
