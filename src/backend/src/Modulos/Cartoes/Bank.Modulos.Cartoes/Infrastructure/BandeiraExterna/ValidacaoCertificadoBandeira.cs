using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Infrastructure.BandeiraExterna;

/// <summary>
/// Validação do certificado da bandeira (specs/025-bandeira-externa, R10; FR-031a): com <c>CertificadoAc</c>, a cadeia
/// é validada só contra essa AC (<see cref="X509ChainTrustMode.CustomRootTrust"/>), mais o nome do host; sem ela, vale o
/// repositório do sistema. Nunca aceita qualquer certificado. Uma falha vai para o log com o motivo.
/// </summary>
internal static partial class ValidacaoCertificadoBandeira
{
    public static RemoteCertificateValidationCallback Criar(IOptions<BandeiraOptions> opcoes, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentNullException.ThrowIfNull(logger);
        var caminho = opcoes.Value.CertificadoAc;
        // Só os bytes ficam guardados: cada validação monta a própria cópia, que a cadeia pode descartar.
        byte[]? ac = null;
        if (!string.IsNullOrWhiteSpace(caminho))
        {
            using var lido = LerCertificado(caminho);
            ac = lido.RawData;
        }

        return (_, certificado, _, erros) =>
        {
            if (ac is null)
            {
                return Registrar(logger, erros == SslPolicyErrors.None, erros, "repositório do sistema");
            }

            // O nome do host e a presença do certificado valem sempre; a cadeia, só contra a AC configurada.
            var outrosErros = erros & ~SslPolicyErrors.RemoteCertificateChainErrors;
            if (certificado is null || outrosErros != SslPolicyErrors.None)
            {
                return Registrar(logger, false, erros, "sem certificado ou nome do host divergente");
            }

            using var cadeia = new X509Chain();
            cadeia.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            using var raiz = X509CertificateLoader.LoadCertificate(ac);
            cadeia.ChainPolicy.CustomTrustStore.Add(raiz);
            cadeia.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            using var servidor = X509CertificateLoader.LoadCertificate(certificado.GetRawCertData());
            var valida = cadeia.Build(servidor);
            var status = string.Join(", ", cadeia.ChainStatus.Select(s => s.Status));
            return Registrar(logger, valida, erros, valida ? "cadeia válida" : $"cadeia: {status}");
        };
    }

    private static bool Registrar(ILogger logger, bool valida, SslPolicyErrors erros, string detalhe)
    {
        if (!valida)
        {
            LogCertificadoRecusado(logger, erros, detalhe);
        }

        return valida;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Certificado da bandeira recusado: {Erros} ({Detalhe})")]
    private static partial void LogCertificadoRecusado(ILogger logger, SslPolicyErrors erros, string detalhe);
}
