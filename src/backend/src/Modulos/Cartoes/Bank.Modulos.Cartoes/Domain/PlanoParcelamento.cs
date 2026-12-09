using System.Globalization;
using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>
/// Parcelamento de um valor (specs/026-parcelamento-compras, FR-002 a FR-005; research R3): sem juros até
/// <see cref="ParcelasSemJuros"/>, 2% por parcela acima disso (arredondamento bancário, ao centavo), parcela mínima de
/// <see cref="ParcelaMinima"/> e a diferença de centavos na 1ª parcela. Única fonte das opções e do lançamento (SC-003).
/// </summary>
internal sealed record PlanoParcelamento
{
    public const string Campo = "parcelas";
    public const int MaximoParcelas = 24;
    public const int ParcelasSemJuros = 12;
    public const int JurosPorParcelaAcimaPercentual = 2;
    public const decimal ParcelaMinima = 30.00m;

    private PlanoParcelamento(decimal valor, int parcelas)
    {
        Valor = valor;
        Parcelas = parcelas;
        JurosPercentual = Math.Max(0, parcelas - ParcelasSemJuros) * JurosPorParcelaAcimaPercentual;

        // ToEven explícito: os juros de atraso (JurosAtraso) usam AwayFromZero (clarificação de 2026-12-09).
        Total = Dinheiro.NormalizarEscala(valor + Math.Round(valor * JurosPercentual / 100, 2, MidpointRounding.ToEven));
        ValorDemaisParcelas = Dinheiro.NormalizarEscala(Math.Truncate(Total * 100 / parcelas) / 100);
        ValorPrimeiraParcela = Dinheiro.NormalizarEscala(Total - (ValorDemaisParcelas * (parcelas - 1)));
    }

    /// <summary>Valor da cobrança, sem juros.</summary>
    public decimal Valor { get; }

    public int Parcelas { get; }

    public decimal JurosPercentual { get; }

    /// <summary>Total no cartão, com juros: o valor enviado à bandeira.</summary>
    public decimal Total { get; }

    public decimal ValorPrimeiraParcela { get; }

    public decimal ValorDemaisParcelas { get; }

    public bool ComJuros => JurosPercentual > 0;

    /// <summary>Plano para o valor, ou erro de validação no campo <see cref="Campo"/> (FR-002, FR-005).</summary>
    public static Resultado<PlanoParcelamento> Criar(decimal valor, int parcelas)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);
        if (parcelas is < 1 or > MaximoParcelas)
        {
            return Resultado.Falha<PlanoParcelamento>(Erro.Validacao(Campo, $"Escolha de 1 a {MaximoParcelas} parcelas."));
        }

        var plano = new PlanoParcelamento(valor, parcelas);
        if (!plano.Valido)
        {
            var mensagem = string.Create(
                CultureInfo.InvariantCulture,
                $"Neste valor, o máximo é {OpcoesParcelamento.MaximoPara(valor)} parcela(s) de pelo menos R$ 30,00.");
            return Resultado.Falha<PlanoParcelamento>(Erro.Validacao(Campo, mensagem));
        }

        return Resultado.Ok(plano);
    }

    /// <summary>Compra à vista (1 parcela, sem juros).</summary>
    public static PlanoParcelamento AVista(decimal valor) => Criar(valor, 1).Valor;

    /// <summary>Planos de 1 a 24 sem validar, para as opções.</summary>
    internal static PlanoParcelamento Calcular(decimal valor, int parcelas) => new(valor, parcelas);

    /// <summary>À vista vale sempre; parcelado só com a menor parcela (as demais) de pelo menos R$ 30,00.</summary>
    internal bool Valido => Parcelas == 1 || ValorDemaisParcelas >= ParcelaMinima;

    /// <summary>Valor da parcela <paramref name="numero"/> (1 a <see cref="Parcelas"/>).</summary>
    public decimal ValorDaParcela(int numero)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(numero, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(numero, Parcelas);
        return numero == 1 ? ValorPrimeiraParcela : ValorDemaisParcelas;
    }
}
