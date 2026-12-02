using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;

/// <summary>
/// Seção <c>Cartoes:Bandeira</c> (specs/025-bandeira-externa, R5, R7, R10, R11). Chave e certificado ficam fora do
/// repositório (FR-032): user-secrets, variável de ambiente ou arquivo montado.
/// </summary>
internal sealed class BandeiraOptions
{
    public const string Secao = "Cartoes:Bandeira";

    /// <summary>Base da API da bandeira; só <c>https</c> (FR-031a).</summary>
    public Uri? Url { get; set; }

    /// <summary>Enviada em <c>X-Api-Key</c> (R11).</summary>
    public string ChaveApi { get; set; } = string.Empty;

    /// <summary>Caminho do certificado (PEM ou DER) da AC que assina o da bandeira; sem ele, vale o repositório do sistema (R10).</summary>
    public string? CertificadoAc { get; set; }

    public TimeSpan TempoTotal { get; set; } = TimeSpan.FromSeconds(4.5);

    public TimeSpan TempoPorTentativa { get; set; } = TimeSpan.FromSeconds(2);

    public int NovasTentativas { get; set; } = 1;

    public TimeSpan EsperaNovaTentativa { get; set; } = TimeSpan.FromMilliseconds(200);

    public double CircuitoProporcaoFalhas { get; set; } = 0.5;

    public TimeSpan CircuitoJanela { get; set; } = TimeSpan.FromSeconds(30);

    public int CircuitoMinimoChamadas { get; set; } = 5;

    public TimeSpan CircuitoPausa { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Nova tentativa dos avisos (filas da bandeira): 5 s, 30 s, 2 min, 10 min, 30 min e 1 h ×19 ≈ 24 h (R7).</summary>
    public IList<int> IntervalosNovaTentativaMs { get; } = [];

    /// <summary>Rotina de registro dos cartões pendentes (R6).</summary>
    public TimeSpan IntervaloRegistroPendentes { get; set; } = TimeSpan.FromSeconds(30);

    public int LoteRegistroPendentes { get; set; } = 50;

    public static readonly IReadOnlyList<int> IntervalosPadrao =
        [5_000, 30_000, 120_000, 600_000, 1_800_000, .. Enumerable.Repeat(3_600_000, 19)];

    /// <summary>Os intervalos configurados ou, sem configuração, os do R7.</summary>
    public IReadOnlyList<int> Intervalos => IntervalosNovaTentativaMs.Count > 0 ? [.. IntervalosNovaTentativaMs] : IntervalosPadrao;
}

/// <summary>Valida na inicialização: URL https, chave, AC legível (se houver), tempos e intervalos coerentes.</summary>
internal sealed class ValidadorBandeiraOptions : IValidateOptions<BandeiraOptions>
{
    public ValidateOptionsResult Validate(string? name, BandeiraOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var falhas = new List<string>();
        var secao = BandeiraOptions.Secao;

        if (options.Url is not { IsAbsoluteUri: true } url || url.Scheme != Uri.UriSchemeHttps)
        {
            falhas.Add($"{secao}:Url é obrigatória e precisa usar https.");
        }

        if (string.IsNullOrWhiteSpace(options.ChaveApi))
        {
            falhas.Add($"{secao}:ChaveApi é obrigatória.");
        }

        if (!string.IsNullOrWhiteSpace(options.CertificadoAc) && !CertificadoLegivel(options.CertificadoAc))
        {
            falhas.Add($"{secao}:CertificadoAc não é um certificado legível.");
        }

        if (options.TempoTotal <= TimeSpan.Zero || options.TempoPorTentativa <= TimeSpan.Zero || options.TempoPorTentativa > options.TempoTotal)
        {
            falhas.Add($"{secao}: TempoTotal e TempoPorTentativa precisam ser positivos, e a tentativa não pode passar do total.");
        }

        if (options.NovasTentativas < 0 || options.EsperaNovaTentativa < TimeSpan.Zero)
        {
            falhas.Add($"{secao}: NovasTentativas e EsperaNovaTentativa não podem ser negativos.");
        }

        if (options.CircuitoProporcaoFalhas is <= 0 or > 1 || options.CircuitoMinimoChamadas < 2
            || options.CircuitoJanela <= TimeSpan.Zero || options.CircuitoPausa <= TimeSpan.Zero)
        {
            falhas.Add($"{secao}: circuito com proporção em (0, 1], mínimo de 2 chamadas e janela e pausa positivas.");
        }

        var intervalos = options.Intervalos;
        if (intervalos[0] <= 0 || intervalos.Zip(intervalos.Skip(1)).Any(par => par.Second < par.First))
        {
            falhas.Add($"{secao}:IntervalosNovaTentativaMs precisa ter intervalos positivos e crescentes.");
        }

        if (options.IntervaloRegistroPendentes <= TimeSpan.Zero || options.LoteRegistroPendentes <= 0)
        {
            falhas.Add($"{secao}: IntervaloRegistroPendentes e LoteRegistroPendentes precisam ser positivos.");
        }

        return falhas.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(falhas);
    }

    private static bool CertificadoLegivel(string caminho)
    {
        try
        {
            using var certificado = ValidacaoCertificadoBandeira.LerCertificado(caminho);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}

/// <summary>Leitura do certificado da AC (PEM ou DER).</summary>
internal static partial class ValidacaoCertificadoBandeira
{
    public static X509Certificate2 LerCertificado(string caminho) =>
        X509CertificateLoader.LoadCertificateFromFile(caminho);
}
