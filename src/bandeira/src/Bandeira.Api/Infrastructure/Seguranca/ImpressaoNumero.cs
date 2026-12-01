using System.Security.Cryptography;
using System.Text;
using Bandeira.Api.Application.Abstracoes;
using Microsoft.Extensions.Options;

namespace Bandeira.Api.Infrastructure.Seguranca;

/// <summary>Seção <c>Bandeira</c>: a chave da impressão do número (R3, FR-032: fora do repositório).</summary>
internal sealed class ChaveImpressaoOptions
{
    public const string Secao = "Bandeira";
    public const int TamanhoMinimoBytes = 32;

    public string ChaveImpressao { get; set; } = string.Empty;
}

internal sealed class ValidarChaveImpressao : IValidateOptions<ChaveImpressaoOptions>
{
    public ValidateOptionsResult Validate(string? name, ChaveImpressaoOptions options) =>
        Encoding.UTF8.GetByteCount(options?.ChaveImpressao ?? string.Empty) >= ChaveImpressaoOptions.TamanhoMinimoBytes
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"Bandeira:ChaveImpressao precisa ter pelo menos {ChaveImpressaoOptions.TamanhoMinimoBytes} bytes.");
}

/// <summary>
/// HMAC-SHA256 do número com a chave da bandeira, em hexadecimal (64 caracteres): acha o cartão
/// sem gravar o número (R3). Sem a chave, a impressão não revela o número.
/// </summary>
internal sealed class ImpressaoNumero(IOptions<ChaveImpressaoOptions> opcoes) : IImpressaoNumero
{
    private readonly byte[] _chave = Encoding.UTF8.GetBytes(opcoes.Value.ChaveImpressao);

    public string Calcular(string numero)
    {
        ArgumentException.ThrowIfNullOrEmpty(numero);
        return Convert.ToHexStringLower(HMACSHA256.HashData(_chave, Encoding.UTF8.GetBytes(numero)));
    }
}
