using System.Globalization;

namespace Bank.Modulos.Notificacoes.Domain;

/// <summary>
/// Formatos dos textos das notificações (specs/011-notificacoes-auditoria, research R5; specs/028-notificacoes-clientes,
/// data-model §1): reais como <c>1.234,56</c>, data como <c>dd/MM/yyyy</c> e mês por extenso em português, sem depender
/// da cultura do processo, porque a solução roda com <c>InvariantGlobalization</c>.
/// </summary>
internal static class FormatoTexto
{
    private static readonly NumberFormatInfo FormatoReais = CriarFormatoReais();

    private static readonly string[] Meses =
    [
        "janeiro", "fevereiro", "março", "abril", "maio", "junho",
        "julho", "agosto", "setembro", "outubro", "novembro", "dezembro",
    ];

    /// <summary>Valor em reais sem o símbolo: <c>1.234,56</c>.</summary>
    public static string Reais(decimal valor) => valor.ToString("#,##0.00", FormatoReais);

    /// <summary>Data no formato <c>dd/MM/yyyy</c>.</summary>
    public static string Data(DateOnly data) => data.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture);

    /// <summary>Nome do mês por extenso, em minúsculas.</summary>
    public static string Mes(DateOnly data) => Meses[data.Month - 1];

    /// <summary>Nome aparado e cortado no tamanho máximo; nulo se ausente ou em branco.</summary>
    public static string? Nome(string? nome, int tamanhoMaximo)
    {
        var aparado = nome?.Trim();
        if (string.IsNullOrEmpty(aparado))
        {
            return null;
        }

        return aparado.Length > tamanhoMaximo ? aparado[..tamanhoMaximo].TrimEnd() : aparado;
    }

    private static NumberFormatInfo CriarFormatoReais()
    {
        var formato = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        formato.NumberDecimalSeparator = ",";
        formato.NumberGroupSeparator = ".";
        return NumberFormatInfo.ReadOnly(formato);
    }
}
