namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Código e nome da bandeira; também o formato HTTP usado pelas rotas de Cartões e de Cobranças, para o OpenAPI ter
/// um só schema (specs/021-modulo-cartoes, research R14).
/// </summary>
public sealed record BandeiraResposta(string Codigo, string Nome);
