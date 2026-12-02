namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Código de autorização: 6 caracteres de A-Z e 0-9, gerado pela bandeira externa (specs/014-cartao-credito-cobrancas,
/// FR-017; specs/025-bandeira-externa, data-model §1).
/// </summary>
internal static class CodigoAutorizacao
{
    public const int Tamanho = 6;
}
