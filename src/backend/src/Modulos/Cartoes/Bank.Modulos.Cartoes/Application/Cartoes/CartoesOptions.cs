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

    /// <summary>Mínimo do pagamento parcial, em % do valor a pagar (specs/027-pagamento-parcial-estorno, FR-002).</summary>
    public decimal PagamentoMinimoPercentual { get; set; } = 30.00m;

    /// <summary>Juros de um mês sobre o saldo anterior (specs/027-pagamento-parcial-estorno, FR-005).</summary>
    public decimal JurosSaldoAnteriorMensalPercentual { get; set; } = 15.00m;

    /// <summary>Dias corridos, desde a compra, em que o cobrador pode pedir o estorno; o último incluso (FR-009).</summary>
    public int PrazoEstornoDias { get; set; } = 30;

    /// <summary>
    /// Dias corridos antes do vencimento em que a rotina diária gera o lembrete de fatura a vencer, de 1 a 10
    /// (specs/028-notificacoes-clientes, FR-010; research R4).
    /// </summary>
    public int AntecedenciaLembreteDias { get; set; } = 3;

    /// <summary>Rotinas do estorno no Worker (specs/027-pagamento-parcial-estorno, R6, R7).</summary>
    public EstornoCartoesOptions Estorno { get; set; } = new();
}

/// <summary>Seção <c>Cartoes:Estorno</c>: busca dos avisos da bandeira e expiração dos pedidos sem decisão.</summary>
internal sealed class EstornoCartoesOptions
{
    /// <summary>Liga as duas rotinas do Worker.</summary>
    public bool Habilitado { get; set; } = true;

    /// <summary>Sem decisão da bandeira nesse tempo desde o envio, o estorno expira (R7).</summary>
    public TimeSpan ExpiraApos { get; set; } = TimeSpan.FromHours(48);

    /// <summary>Intervalo da busca de avisos na bandeira (R6).</summary>
    public TimeSpan IntervaloAvisos { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Intervalo da rotina de expiração.</summary>
    public TimeSpan IntervaloExpiracao { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Avisos pedidos por busca e estornos expirados por rodada (1 a 200).</summary>
    public int Lote { get; set; } = 50;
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

        foreach (var (nome, valor) in new[]
        {
            (nameof(CartoesOptions.JurosAtrasoMensalPercentual), options.JurosAtrasoMensalPercentual),
            (nameof(CartoesOptions.JurosSaldoAnteriorMensalPercentual), options.JurosSaldoAnteriorMensalPercentual),
        })
        {
            if (valor is < 0 or > 100 || !Dinheiro.TemAteDuasCasas(valor))
            {
                falhas.Add($"{CartoesOptions.Secao}:{nome} deve estar entre 0 e 100 e ter no máximo 2 casas decimais.");
            }
        }

        if (options.PagamentoMinimoPercentual is <= 0 or > 100 || !Dinheiro.TemAteDuasCasas(options.PagamentoMinimoPercentual))
        {
            falhas.Add($"{CartoesOptions.Secao}:{nameof(CartoesOptions.PagamentoMinimoPercentual)} deve ser maior que 0, até 100, e ter no máximo 2 casas decimais.");
        }

        if (options.PrazoEstornoDias is < 1 or > 365)
        {
            falhas.Add($"{CartoesOptions.Secao}:{nameof(CartoesOptions.PrazoEstornoDias)} deve estar entre 1 e 365.");
        }

        if (options.AntecedenciaLembreteDias is < 1 or > 10)
        {
            falhas.Add($"{CartoesOptions.Secao}:{nameof(CartoesOptions.AntecedenciaLembreteDias)} deve estar entre 1 e 10.");
        }

        var estorno = options.Estorno;
        if (estorno is null)
        {
            falhas.Add($"{CartoesOptions.Secao}:{nameof(CartoesOptions.Estorno)} é obrigatória.");
        }
        else
        {
            foreach (var (nome, valor) in new[]
            {
                (nameof(EstornoCartoesOptions.ExpiraApos), estorno.ExpiraApos),
                (nameof(EstornoCartoesOptions.IntervaloAvisos), estorno.IntervaloAvisos),
                (nameof(EstornoCartoesOptions.IntervaloExpiracao), estorno.IntervaloExpiracao),
            })
            {
                if (valor <= TimeSpan.Zero)
                {
                    falhas.Add($"{CartoesOptions.Secao}:{nameof(CartoesOptions.Estorno)}:{nome} deve ser maior que zero.");
                }
            }

            if (estorno.Lote is < 1 or > 200)
            {
                falhas.Add($"{CartoesOptions.Secao}:{nameof(CartoesOptions.Estorno)}:{nameof(EstornoCartoesOptions.Lote)} deve estar entre 1 e 200.");
            }
        }

        return falhas.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(falhas);
    }
}
