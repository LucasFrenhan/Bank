using Bank.Modulos.Cartoes.Application.Estornos;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Application.Processamento;
using Bank.Modulos.Cobrancas.Application.Observabilidade;
using Bank.Modulos.Cobrancas.Application.Processamento;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.IntegrationTests;

/// <summary>
/// API dos testes de cartão (specs/014-cartao-credito-cobrancas, research R17): relógio ajustável, saldo inicial PF
/// de R$ 5.000,00 e o processamento diário registrado, para chamá-lo sem o Worker.
/// </summary>
public class CartoesApiFactory : BankApiFactory
{
    public RelogioAjustavel Relogio { get; } = new();

    /// <summary>
    /// Uma rodada do processamento diário no horário do relógio: a rotina de Cartões e depois a de recebíveis, como o
    /// Worker faz numa rodada (specs/021-modulo-cartoes, research R9).
    /// </summary>
    public async Task<ResumoRodada> ProcessarAsync()
    {
        await using var escopo = CriarEscopo();
        var cartoes = await escopo.ServiceProvider.GetRequiredService<ProcessarCartoesDoDia>().ExecutarAsync(TestContext.Current.CancellationToken);
        var recebiveis = await escopo.ServiceProvider.GetRequiredService<ProcessarRecebiveisDoDia>().ExecutarAsync(TestContext.Current.CancellationToken);
        return new ResumoRodada(cartoes.ComprasLancadas, cartoes.FaturasLiberadas, recebiveis.RecebiveisLiquidados, cartoes.Falhas + recebiveis.Falhas);
    }

    /// <summary>Ajusta o relógio e roda o processamento.</summary>
    public Task<ResumoRodada> ProcessarEmAsync(DateTimeOffset instante)
    {
        Relogio.Agora = instante;
        return ProcessarAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration(configuracao => configuracao.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Carteiras:SaldoInicial:PessoaFisica"] = "5000.00",
            ["Transferencias:Limites:PessoaFisica:PorOperacao"] = "1000.00",
            ["Transferencias:Limites:PessoaFisica:Diario"] = "1000.00",
        }));
        builder.ConfigureTestServices(servicos =>
        {
            servicos.AddSingleton<TimeProvider>(Relogio);
            // Rotinas de Cartões e de recebíveis sem os serviços hospedados do Worker (specs/021-modulo-cartoes, research R9;
            // specs/022-modulo-cobrancas, research R11).
            servicos.AddSingleton<MetricasProcessamentoRecebiveis>();
            servicos.AddScoped<ProcessarRecebiveisDoDia>();
            servicos.AddScoped<ExpirarCobrancas>(); // specs/030-cobrancas-recebidas
            servicos.AddSingleton<MetricasProcessamentoCartoes>();
            servicos.AddScoped<ProcessarCartoesDoDia>();
            // Decisões e expiração dos estornos, que no Worker rodam nos serviços hospedados (specs/027-pagamento-parcial-estorno).
            servicos.AddScoped<ReceberAvisoEstorno>();
            servicos.AddScoped<ExpirarEstornos>();
        });
    }
}

/// <summary>O que as duas rotinas do processamento diário fizeram numa rodada.</summary>
public sealed record ResumoRodada(int ComprasLancadas, int FaturasLiberadas, int RecebiveisLiquidados, int Falhas)
{
    public static readonly ResumoRodada Vazio = new(0, 0, 0, 0);
}
