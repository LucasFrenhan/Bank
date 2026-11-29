using System.Security.Cryptography;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Código de autorização da bandeira simulada: 6 caracteres de A-Z e 0-9 (specs/014-cartao-credito-cobrancas, FR-017).</summary>
internal static class CodigoAutorizacao
{
    public const int Tamanho = 6;

    private const string Alfabeto = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    public static string Novo() => RandomNumberGenerator.GetString(Alfabeto, Tamanho);
}
