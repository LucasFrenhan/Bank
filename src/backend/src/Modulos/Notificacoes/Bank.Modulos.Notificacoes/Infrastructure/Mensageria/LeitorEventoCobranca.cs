using System.Globalization;
using System.Text.Json;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Lê os eventos de encerramento de cobrança v1 (specs/030-cobrancas-recebidas, contracts/eventos.md §1 a §3), que
/// diferem só em poucos campos, com as regras de <see cref="LeitorCobrancaPaga"/>: tipo ou versão diferente, JSON inválido,
/// campo obrigatório ausente (inclusive <c>moeda</c>) ou moeda diferente de <c>BRL</c> tornam a mensagem inválida.
/// </summary>
internal static class LeitorEventoCobranca
{
    /// <summary>O que muda de um evento para o outro.</summary>
    /// <param name="DoLojista">O evento leva o nome da loja, e a destinatária é opcional; nos outros, o contrário.</param>
    /// <param name="ComPrazo">O evento leva <c>validaAte</c>.</param>
    internal sealed record Formato(string Tipo, int Versao, bool DoLojista = false, bool ComPrazo = false);

    public static readonly Formato Recusada = new(CobrancaRecusadaV1.Tipo, CobrancaRecusadaV1.VersaoAtual);
    public static readonly Formato Expirada = new(CobrancaExpiradaV1.Tipo, CobrancaExpiradaV1.VersaoAtual, ComPrazo: true);
    public static readonly Formato Cancelada = new(CobrancaCanceladaV1.Tipo, CobrancaCanceladaV1.VersaoAtual, DoLojista: true);

    public static LeituraMensagem<NotificacaoEncerramentoCobranca> Ler(MensagemDeEvento mensagem, Formato formato)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        ArgumentNullException.ThrowIfNull(formato);

        Guid? idDaMensagem = Guid.TryParse(mensagem.IdDaMensagem, out var id) ? id : null;

        if (!string.Equals(mensagem.Tipo, formato.Tipo, StringComparison.Ordinal))
        {
            return Invalida($"Tipo de evento desconhecido: '{mensagem.Tipo}'.", idDaMensagem);
        }

        ConteudoLido? lido;
        try
        {
            lido = JsonSerializer.Deserialize<ConteudoLido>(mensagem.Corpo.Span, CobrancaRecusadaV1.Json);
        }
        catch (JsonException)
        {
            // Sem a mensagem da exceção: ela pode repetir trechos do corpo.
            return Invalida("Corpo inválido.", idDaMensagem);
        }

        if (lido is null)
        {
            return Invalida("Corpo vazio.", idDaMensagem);
        }

        var eventoId = lido.EventoId ?? idDaMensagem;
        var versao = mensagem.VersaoNoCabecalho ?? lido.Versao;
        if (versao != formato.Versao)
        {
            return Invalida($"Versão de schema não suportada: {versao?.ToString(CultureInfo.InvariantCulture) ?? "ausente"}.", eventoId);
        }

        var ausentes = new List<string>();
        Exigir(lido.EventoId, "eventoId", ausentes);
        Exigir(lido.CobrancaId, "cobrancaId", ausentes);
        Exigir(lido.LojistaUsuarioId, "lojistaUsuarioId", ausentes);
        if (formato.DoLojista)
        {
            Exigir(lido.LojistaNome, "lojistaNome", ausentes);
        }
        else
        {
            Exigir(lido.DestinatarioUsuarioId, "destinatarioUsuarioId", ausentes);
            Exigir(lido.DestinatarioNome, "destinatarioNome", ausentes);
        }

        Exigir(lido.Valor, "valor", ausentes);
        Exigir(lido.Moeda, "moeda", ausentes);
        if (formato.ComPrazo)
        {
            Exigir(lido.ValidaAte, "validaAte", ausentes);
        }

        Exigir(lido.OcorridoEm, "ocorridoEm", ausentes);
        if (ausentes.Count > 0)
        {
            return Invalida($"Campos obrigatórios ausentes: {string.Join(", ", ausentes)}.", eventoId);
        }

        if (!string.Equals(lido.Moeda, CobrancaRecusadaV1.MoedaBrl, StringComparison.Ordinal))
        {
            return Invalida("Moeda não suportada.", eventoId);
        }

        if (lido.DestinatarioUsuarioId == Guid.Empty)
        {
            return Invalida("destinatarioUsuarioId inválido.", eventoId);
        }

        return LeituraMensagem<NotificacaoEncerramentoCobranca>.Ok(
            new NotificacaoEncerramentoCobranca(
                EventoId.De(lido.EventoId!.Value),
                CobrancaId.De(lido.CobrancaId!.Value),
                UsuarioId.De(lido.LojistaUsuarioId!.Value),
                lido.DestinatarioUsuarioId is { } destinatario ? UsuarioId.De(destinatario) : null,
                (formato.DoLojista ? lido.LojistaNome : lido.DestinatarioNome)!,
                lido.Valor!.Value),
            lido.EventoId.Value);
    }

    private static LeituraMensagem<NotificacaoEncerramentoCobranca> Invalida(string erro, Guid? eventoId) =>
        LeituraMensagem<NotificacaoEncerramentoCobranca>.Invalida(erro, eventoId);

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
        string? DestinatarioNome,
        decimal? Valor,
        string? Moeda,
        DateOnly? ValidaAte,
        DateTimeOffset? OcorridoEm);
}
