namespace Bank.Modulos.Contas.Contratos;

/// <summary>
/// Operação que gerou um lançamento: tipo e identificador, sem chave estrangeira (specs/019-modulo-contas, FR-015;
/// research R3). A abertura não tem origem.
/// </summary>
public sealed record OrigemLancamento(TipoOrigem Tipo, OrigemId Id);
