using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Bandeira.Api.Application.Idempotencia;

/// <summary>
/// Hash da requisição para a idempotência (SHA-256 em hexadecimal): mesma chave com outro corpo → 422.
/// Os campos entram normalizados (valores com 2 casas, invariante) e o número entra pela impressão,
/// nunca em claro: o hash gravado não pode servir para descobrir o número.
/// </summary>
internal static class HashRequisicao
{
    public static string Calcular(params object?[] campos)
    {
        var normalizado = string.Join('\u001f', campos.Select(Normalizar));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizado)));
    }

    private static string Normalizar(object? campo) => campo switch
    {
        null => string.Empty,
        decimal valor => valor.ToString("F2", CultureInfo.InvariantCulture),
        IEnumerable<Guid> ids => string.Join(',', ids.Order()),
        IFormattable formatavel => formatavel.ToString(null, CultureInfo.InvariantCulture),
        _ => campo.ToString() ?? string.Empty,
    };
}
