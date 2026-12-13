using System.Globalization;
using System.Text.Json;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Lê os eventos de fatura de Cartões v1 (specs/028-notificacoes-clientes, contracts/eventos.md §2 a §4), que têm o mesmo
/// formato, com as regras de <see cref="LeitorCobrancaPaga"/>: tipo ou versão diferente, JSON inválido, campo obrigatório
/// ausente (inclusive <c>moeda</c>) ou moeda diferente de <c>BRL</c> tornam a mensagem inválida.
/// </summary>
internal static class LeitorEventoFatura
{
    public static LeituraMensagem<NotificacaoFatura> Ler(MensagemDeEvento mensagem, string tipoEsperado, int versaoSuportada)
    {
        ArgumentNullException.ThrowIfNull(mensagem);

        Guid? idDaMensagem = Guid.TryParse(mensagem.IdDaMensagem, out var id) ? id : null;

        if (!string.Equals(mensagem.Tipo, tipoEsperado, StringComparison.Ordinal))
        {
            return LeituraMensagem<NotificacaoFatura>.Invalida($"Tipo de evento desconhecido: '{mensagem.Tipo}'.", idDaMensagem);
        }

        ConteudoLido? lido;
        try
        {
            lido = JsonSerializer.Deserialize<ConteudoLido>(mensagem.Corpo.Span, FaturaLiberadaV1.Json);
        }
        catch (JsonException)
        {
            // Sem a mensagem da exceção: ela pode repetir trechos do corpo.
            return LeituraMensagem<NotificacaoFatura>.Invalida("Corpo inválido.", idDaMensagem);
        }

        if (lido is null)
        {
            return LeituraMensagem<NotificacaoFatura>.Invalida("Corpo vazio.", idDaMensagem);
        }

        var versao = mensagem.VersaoNoCabecalho ?? lido.Versao;
        if (versao != versaoSuportada)
        {
            return LeituraMensagem<NotificacaoFatura>.Invalida(
                $"Versão de schema não suportada: {versao?.ToString(CultureInfo.InvariantCulture) ?? "ausente"}.", lido.EventoId ?? idDaMensagem);
        }

        var ausentes = new List<string>();
        Exigir(lido.EventoId, "eventoId", ausentes);
        Exigir(lido.FaturaId, "faturaId", ausentes);
        Exigir(lido.CartaoId, "cartaoId", ausentes);
        Exigir(lido.TitularUsuarioId, "titularUsuarioId", ausentes);
        Exigir(lido.UltimosDigitosCartao, "ultimosDigitosCartao", ausentes);
        Exigir(lido.Competencia, "competencia", ausentes);
        Exigir(lido.Valor, "valor", ausentes);
        Exigir(lido.Moeda, "moeda", ausentes);
        Exigir(lido.Vencimento, "vencimento", ausentes);
        Exigir(lido.OcorridoEm, "ocorridoEm", ausentes);
        if (ausentes.Count > 0)
        {
            return LeituraMensagem<NotificacaoFatura>.Invalida($"Campos obrigatórios ausentes: {string.Join(", ", ausentes)}.", lido.EventoId ?? idDaMensagem);
        }

        if (!string.Equals(lido.Moeda, FaturaLiberadaV1.MoedaBrl, StringComparison.Ordinal))
        {
            return LeituraMensagem<NotificacaoFatura>.Invalida("Moeda não suportada.", lido.EventoId);
        }

        if (lido.UltimosDigitosCartao is not { Length: 4 } digitos || !digitos.All(char.IsAsciiDigit))
        {
            return LeituraMensagem<NotificacaoFatura>.Invalida("ultimosDigitosCartao deve ter exatamente 4 dígitos.", lido.EventoId);
        }

        if (!DateOnly.TryParseExact(lido.Competencia + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var competencia))
        {
            return LeituraMensagem<NotificacaoFatura>.Invalida("competencia deve estar no formato yyyy-MM.", lido.EventoId);
        }

        return LeituraMensagem<NotificacaoFatura>.Ok(
            new NotificacaoFatura(
                EventoId.De(lido.EventoId!.Value),
                RecursoNotificacaoId.De(lido.FaturaId!.Value),
                UsuarioId.De(lido.TitularUsuarioId!.Value),
                digitos,
                competencia,
                lido.Valor!.Value,
                lido.Vencimento!.Value),
            lido.EventoId.Value);
    }

    private static void Exigir<T>(T? valor, string campo, List<string> ausentes)
        where T : struct
    {
        if (valor is null || EqualityComparer<T>.Default.Equals(valor.Value, default))
        {
            ausentes.Add(campo);
        }
    }

    private static void Exigir(string? valor, string campo, List<string> ausentes)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            ausentes.Add(campo);
        }
    }

    /// <summary>Forma de leitura: tudo opcional, para distinguir ausência de valor.</summary>
    private sealed record ConteudoLido(
        Guid? EventoId,
        int? Versao,
        Guid? FaturaId,
        Guid? CartaoId,
        Guid? TitularUsuarioId,
        string? UltimosDigitosCartao,
        string? Competencia,
        decimal? Valor,
        string? Moeda,
        DateOnly? Vencimento,
        DateTimeOffset? OcorridoEm);
}
