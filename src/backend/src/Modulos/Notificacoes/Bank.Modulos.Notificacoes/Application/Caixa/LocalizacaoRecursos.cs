using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Domain;

namespace Bank.Modulos.Notificacoes.Application.Caixa;

/// <summary>Notificação com a localização da fatura, quando o recurso é uma fatura localizada em Cartões.</summary>
internal sealed record NotificacaoLocalizada(NotificacaoCliente Notificacao, LocalizacaoFatura? Fatura);

/// <summary>
/// Localiza as faturas das notificações na hora da leitura, pelo contrato público de Cartões 1.4.0, numa chamada por lote
/// e só quando há fatura (specs/029-notificacoes-frontend, R2). Nada é gravado em Notificações.
/// </summary>
internal sealed class LocalizacaoRecursos(IConsultasCartoes cartoes)
{
    public async Task<IReadOnlyList<NotificacaoLocalizada>> LocalizarAsync(
        UsuarioId usuario, IReadOnlyList<NotificacaoCliente> notificacoes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificacoes);

        var faturas = notificacoes
            .Where(n => n.RecursoTipo == NotificacaoCliente.RecursoFatura)
            .Select(n => ReferenciaFatura.De(n.RecursoId.Valor))
            .Distinct()
            .ToList();
        var localizadas = faturas.Count == 0
            ? new Dictionary<ReferenciaFatura, LocalizacaoFatura>()
            : await cartoes.LocalizarFaturasAsync(usuario, faturas, cancellationToken);

        return [.. notificacoes.Select(n => new NotificacaoLocalizada(
            n,
            n.RecursoTipo == NotificacaoCliente.RecursoFatura ? localizadas.GetValueOrDefault(ReferenciaFatura.De(n.RecursoId.Valor)) : null))];
    }
}
