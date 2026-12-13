using System.Globalization;
using System.Text.Json;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Lê o contrato <c>cobranca.emitida</c> v1 (specs/028-notificacoes-clientes, contracts/eventos.md §1) com as regras de
/// <see cref="LeitorCobrancaPaga"/>: tipo ou versão diferente, JSON inválido, campo obrigatório ausente (inclusive
/// <c>moeda</c>) ou moeda diferente de <c>BRL</c> tornam a mensagem inválida. <c>destinatarioUsuarioId</c> é opcional.
/// </summary>
internal static class LeitorCobrancaEmitida
{
    public static LeituraMensagem<NotificacaoCobrancaEmitida> Ler(MensagemDeEvento mensagem)
    {
        ArgumentNullException.ThrowIfNull(mensagem);

        Guid? idDaMensagem = Guid.TryParse(mensagem.IdDaMensagem, out var id) ? id : null;

        if (!string.Equals(mensagem.Tipo, CobrancaEmitidaV1.Tipo, StringComparison.Ordinal))
        {
            return LeituraMensagem<NotificacaoCobrancaEmitida>.Invalida($"Tipo de evento desconhecido: '{mensagem.Tipo}'.", idDaMensagem);
        }

        ConteudoLido? lido;
        try
        {
            lido = JsonSerializer.Deserialize<ConteudoLido>(mensagem.Corpo.Span, CobrancaEmitidaV1.Json);
        }
        catch (JsonException)
        {
            // Sem a mensagem da exceção: ela pode repetir trechos do corpo.
            return LeituraMensagem<NotificacaoCobrancaEmitida>.Invalida("Corpo inválido.", idDaMensagem);
        }

        if (lido is null)
        {
            return LeituraMensagem<NotificacaoCobrancaEmitida>.Invalida("Corpo vazio.", idDaMensagem);
        }

        var versao = mensagem.VersaoNoCabecalho ?? lido.Versao;
        if (versao != CobrancaEmitidaV1.VersaoAtual)
        {
            return LeituraMensagem<NotificacaoCobrancaEmitida>.Invalida(
                $"Versão de schema não suportada: {versao?.ToString(CultureInfo.InvariantCulture) ?? "ausente"}.", lido.EventoId ?? idDaMensagem);
        }

        var ausentes = new List<string>();
        Exigir(lido.EventoId, "eventoId", ausentes);
        Exigir(lido.CobrancaId, "cobrancaId", ausentes);
        Exigir(lido.LojistaUsuarioId, "lojistaUsuarioId", ausentes);
        Exigir(lido.LojistaNome, "lojistaNome", ausentes);
        Exigir(lido.Valor, "valor", ausentes);
        Exigir(lido.Moeda, "moeda", ausentes);
        Exigir(lido.OcorridoEm, "ocorridoEm", ausentes);
        if (ausentes.Count > 0)
        {
            return LeituraMensagem<NotificacaoCobrancaEmitida>.Invalida($"Campos obrigatórios ausentes: {string.Join(", ", ausentes)}.", lido.EventoId ?? idDaMensagem);
        }

        if (!string.Equals(lido.Moeda, CobrancaEmitidaV1.MoedaBrl, StringComparison.Ordinal))
        {
            return LeituraMensagem<NotificacaoCobrancaEmitida>.Invalida("Moeda não suportada.", lido.EventoId);
        }

        if (lido.DestinatarioUsuarioId == Guid.Empty)
        {
            return LeituraMensagem<NotificacaoCobrancaEmitida>.Invalida("destinatarioUsuarioId inválido.", lido.EventoId);
        }

        return LeituraMensagem<NotificacaoCobrancaEmitida>.Ok(
            new NotificacaoCobrancaEmitida(
                EventoId.De(lido.EventoId!.Value),
                CobrancaId.De(lido.CobrancaId!.Value),
                UsuarioId.De(lido.LojistaUsuarioId!.Value),
                lido.LojistaNome!,
                lido.DestinatarioUsuarioId is { } destinatario ? UsuarioId.De(destinatario) : null,
                lido.Valor!.Value),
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
        Guid? CobrancaId,
        Guid? LojistaUsuarioId,
        string? LojistaNome,
        Guid? DestinatarioUsuarioId,
        decimal? Valor,
        string? Moeda,
        DateTimeOffset? OcorridoEm);
}
