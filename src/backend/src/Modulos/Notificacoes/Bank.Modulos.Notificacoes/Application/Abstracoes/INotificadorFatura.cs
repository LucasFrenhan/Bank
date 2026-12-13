using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;

namespace Bank.Modulos.Notificacoes.Application.Abstracoes;

/// <summary>
/// O que as notificações de fatura precisam (specs/028-notificacoes-clientes, FR-011; contracts/eventos.md §2 e §3): tudo
/// vem no evento, sem ler dados de Cartões. Do cartão, só os 4 últimos dígitos.
/// </summary>
internal sealed record NotificacaoFatura(
    EventoId EventoId,
    RecursoNotificacaoId FaturaId,
    UsuarioId TitularUsuarioId,
    string UltimosDigitosCartao,
    DateOnly Competencia,
    decimal Valor,
    DateOnly Vencimento);

/// <summary>Efeito do consumo de <c>cartoes.fatura-liberada</c>.</summary>
internal interface INotificadorFaturaLiberada
{
    Task NotificarAsync(NotificacaoFatura notificacao, CancellationToken cancellationToken);
}

/// <summary>Efeito do consumo de <c>cartoes.lembrete-vencimento-gerado</c>.</summary>
internal interface INotificadorLembreteVencimento
{
    Task NotificarAsync(NotificacaoFatura notificacao, CancellationToken cancellationToken);
}
