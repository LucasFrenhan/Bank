using Bank.SharedKernel;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Application.Cartoes;

/// <summary>
/// Faixa do limite escolhido pelo cliente e juros por atraso (specs/014-cartao-credito-cobrancas, FR-005, FR-028a;
/// specs/025-bandeira-externa, FR-012).
/// </summary>
internal sealed class CartoesOptions
{
    public const string Secao = "Cartoes";

    public decimal LimiteMinimo { get; set; } = 100.00m;

    public decimal LimiteMaximo { get; set; } = 5000.00m;

    /// <summary>Usado quando a solicitação não informa o limite.</summary>
    public decimal LimitePadrao { get; set; } = 5000.00m;

    public decimal JurosAtrasoMensalPercentual { get; set; } = 15.00m;
}

/// <summary>Valida na inicialização: 0 &lt; mínimo ≤ padrão ≤ máximo e juros entre 0 e 100, todos com até 2 casas.</summary>
internal sealed class ValidadorCartoesOptions : IValidateOptions<CartoesOptions>
{
    public ValidateOptionsResult Validate(string? name, CartoesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var falhas = new List<string>();

        foreach (var (nome, valor) in new[]
        {
            (nameof(CartoesOptions.LimiteMinimo), options.LimiteMinimo),
            (nameof(CartoesOptions.LimiteMaximo), options.LimiteMaximo),
            (nameof(CartoesOptions.LimitePadrao), options.LimitePadrao),
        })
        {
            if (valor <= 0 || !Dinheiro.TemAteDuasCasas(valor))
            {
                falhas.Add($"{CartoesOptions.Secao}:{nome} deve ser maior que zero e ter no máximo 2 casas decimais.");
            }
        }

        if (options.LimiteMinimo > options.LimitePadrao || options.LimitePadrao > options.LimiteMaximo)
        {
            falhas.Add($"{CartoesOptions.Secao}: o limite padrão precisa estar entre o mínimo e o máximo.");
        }

        if (options.JurosAtrasoMensalPercentual is < 0 or > 100 || !Dinheiro.TemAteDuasCasas(options.JurosAtrasoMensalPercentual))
        {
            falhas.Add($"{CartoesOptions.Secao}:{nameof(CartoesOptions.JurosAtrasoMensalPercentual)} deve estar entre 0 e 100 e ter no máximo 2 casas decimais.");
        }

        return falhas.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(falhas);
    }
}
