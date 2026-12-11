using System.Globalization;
using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;

namespace Bandeira.Api.Application;

/// <summary>Regras de formato do contrato v1 (contracts/bandeira-api.md), juntando os erros por campo.</summary>
internal sealed class Validacao
{
    public const int TamanhoNumero = 16;

    private readonly Dictionary<string, List<string>> _erros = [];

    public bool Valida => _erros.Count == 0;

    public static bool NumeroValido(string? numero) =>
        numero is { Length: TamanhoNumero } && numero.All(char.IsAsciiDigit);

    /// <summary><c>MM/AA</c>.</summary>
    public static bool ValidadeValida(string? validade) =>
        validade is { Length: 5 } && validade[2] == '/'
        && validade[..2] is var mes && mes.All(char.IsAsciiDigit) && int.Parse(mes, CultureInfo.InvariantCulture) is >= 1 and <= 12
        && validade[3..].All(char.IsAsciiDigit);

    public static bool DuasCasas(decimal valor) => decimal.Round(valor, 2) == valor;

    public void Exigir(bool condicao, string campo, string mensagem)
    {
        if (condicao)
        {
            return;
        }

        if (!_erros.TryGetValue(campo, out var lista))
        {
            lista = [];
            _erros[campo] = lista;
        }

        lista.Add(mensagem);
    }

    public void ExigirValor(decimal? valor, string campo)
    {
        Exigir(valor is > 0, campo, "Informe um valor positivo.");
        Exigir(valor is null || DuasCasas(valor.Value), campo, "Use no máximo 2 casas decimais.");
    }

    /// <summary>Zero ou positivo, com até 2 casas (pagamento de fatura que só quitou juros; specs/027-pagamento-parcial-estorno, FR-007).</summary>
    public void ExigirValorNaoNegativo(decimal? valor, string campo)
    {
        Exigir(valor is >= 0, campo, "Informe um valor zero ou positivo.");
        Exigir(valor is null || DuasCasas(valor.Value), campo, "Use no máximo 2 casas decimais.");
    }

    public void ExigirMoeda(string? moeda) =>
        Exigir(string.Equals(moeda, CartaoBandeira.Moeda, StringComparison.Ordinal), "moeda", "Só BRL é aceito.");

    public Erro ParaErro() => Erro.Validacao(_erros.ToDictionary(e => e.Key, e => e.Value.ToArray()));
}
