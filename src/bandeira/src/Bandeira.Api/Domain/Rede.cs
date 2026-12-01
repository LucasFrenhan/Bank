namespace Bandeira.Api.Domain;

/// <summary>Rede do cartão, derivada do primeiro dígito do número (4 Visa, 5 Mastercard).</summary>
internal enum Rede
{
    Visa,
    Mastercard,
}

internal static class Redes
{
    public const string Visa = "visa";
    public const string Mastercard = "mastercard";

    /// <summary>Rede pelo primeiro dígito, ou nula se não for de nenhuma.</summary>
    public static Rede? DoNumero(string? numero) => string.IsNullOrEmpty(numero)
        ? null
        : numero[0] switch
        {
            '4' => Rede.Visa,
            '5' => Rede.Mastercard,
            _ => null,
        };

    public static Rede? DeCodigo(string? codigo) => codigo switch
    {
        Visa => Rede.Visa,
        Mastercard => Rede.Mastercard,
        _ => null,
    };

    public static string Codigo(this Rede rede) => rede == Rede.Visa ? Visa : Mastercard;
}
