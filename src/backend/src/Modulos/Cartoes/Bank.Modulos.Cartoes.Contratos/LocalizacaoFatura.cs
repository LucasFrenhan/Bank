namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Onde a fatura é aberta: competência (<c>AAAA-MM</c>) e sequência (≥ 1) na competência; 2 em diante para a fatura
/// adiantada da mesma competência (specs/029-notificacoes-frontend, contracts/bank-api.md §3).
/// </summary>
public sealed record LocalizacaoFatura(ReferenciaFatura Fatura, string Competencia, int Sequencia);
