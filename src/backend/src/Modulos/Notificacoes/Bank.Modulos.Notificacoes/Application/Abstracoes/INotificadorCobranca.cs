using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Notificacoes.Application.Abstracoes;

/// <summary>
/// O que a notificação de uma cobrança paga precisa (specs/014-cartao-credito-cobrancas, FR-035). Sem dados do
/// cartão; o nome do lojista entra só no texto persistido.
/// </summary>
internal sealed record NotificacaoCobranca(
    EventoId EventoId,
    CobrancaId CobrancaId,
    UsuarioId LojistaUsuarioId,
    UsuarioId PagadorUsuarioId,
    decimal Valor,
    string? LojistaNome);

/// <summary>Efeito do consumo de <c>cobranca.paga</c>; nos testes, trocado por dublês que simulam falhas.</summary>
internal interface INotificadorCobranca
{
    Task NotificarAsync(NotificacaoCobranca notificacao, CancellationToken cancellationToken);
}
