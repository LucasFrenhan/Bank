using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Bank.IntegrationTests;

/// <summary>
/// Configuração de limites inválida impede a API de subir, com a mesma mensagem de antes (specs/009-limite-transferencia,
/// FR-016; specs/020-modulo-transferencias, caso-limite "configuração de limites inválida"): prova que o
/// <c>ValidateOnStart</c> continua ligado depois que as opções passam para o módulo.
/// </summary>
public class LimitesInicializacaoTests
{
    [Fact]
    public async Task DiarioMenorQuePorOperacao_ApiNaoSobe()
    {
        await using var factory = new LimitesInvalidosApiFactory();
        await factory.InitializeAsync();

        var excecao = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains(
            "Transferencias:Limites:PessoaFisica:Diario não pode ser menor que o limite por operação.",
            excecao.Failures);
    }

    private sealed class LimitesInvalidosApiFactory : BankApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Transferencias:Limites:PessoaFisica:PorOperacao", "500");
            builder.UseSetting("Transferencias:Limites:PessoaFisica:Diario", "100");
        }
    }
}
