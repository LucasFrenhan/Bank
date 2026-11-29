using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel.Aplicacao;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.IntegrationTests;

/// <summary>
/// Contrato de movimentação de Contas (specs/019-modulo-contas, US1; FR-001 a FR-004, SC-005; research R4): débito e
/// crédito na unidade de trabalho de quem chama, saldo insuficiente sem efeito, falha antes da confirmação sem deixar
/// nada, repetição da mesma origem como duplicidade e uso fora de transação recusado.
/// </summary>
public class MovimentacaoContasTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DebitoECredito_ConfirmadosJuntos()
    {
        var (a, b) = await DuasCarteirasAsync();
        var origem = OrigemId.De(Guid.CreateVersion7());

        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        Assert.True((await contas.DebitarAsync(Movimento(a, 3m, origem), Ct)).Sucesso);
        await contas.CreditarAsync(Movimento(b, 3m, origem), Ct);
        Assert.True((await unidade.ConfirmarAsync(Ct)).Sucesso);

        Assert.Equal((7m, 13m), (await SaldoAsync(a), await SaldoAsync(b)));
        Assert.Equal(2, await LancamentosDaOrigemAsync(origem));
    }

    [Fact]
    public async Task SaldoInsuficiente_SemEfeito()
    {
        var (a, _) = await DuasCarteirasAsync();

        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        var debito = await contas.DebitarAsync(Movimento(a, 10.01m, OrigemId.De(Guid.CreateVersion7())), Ct);
        await unidade.DesfazerAsync(Ct);

        Assert.Equal(ErrosContas.SaldoInsuficiente, Assert.Single(debito.Erros));
        Assert.Equal(10m, await SaldoAsync(a));
    }

    [Fact]
    public async Task FalhaDepoisDoDebito_NadaFica()
    {
        var (a, _) = await DuasCarteirasAsync();
        var origem = OrigemId.De(Guid.CreateVersion7());

        await using (var escopo = factory.CriarEscopo())
        {
            var (unidade, contas) = Servicos(escopo);
            await unidade.IniciarAsync(Ct);
            Assert.True((await contas.DebitarAsync(Movimento(a, 3m, origem), Ct)).Sucesso);
            await unidade.DesfazerAsync(Ct); // como um caso de uso faz ao falhar antes de confirmar
        }

        Assert.Equal(10m, await SaldoAsync(a));
        Assert.Equal(0, await LancamentosDaOrigemAsync(origem));
    }

    [Fact]
    public async Task MesmaOrigemEDirecao_Duplicidade_SemNovoLancamento()
    {
        var (a, _) = await DuasCarteirasAsync();
        var origem = OrigemId.De(Guid.CreateVersion7());
        await DebitarEConfirmarAsync(a, origem);

        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        Assert.True((await contas.DebitarAsync(Movimento(a, 1m, origem), Ct)).Sucesso);
        var confirmacao = await unidade.ConfirmarAsync(Ct);

        Assert.Equal(RestricoesContas.OrigemDuplicada, confirmacao.Restricao);
        Assert.Equal(9m, await SaldoAsync(a));
        Assert.Equal(1, await LancamentosDaOrigemAsync(origem));
    }

    [Fact]
    public async Task SemUnidadeIniciada_ErroDeProgramacao()
    {
        var (a, _) = await DuasCarteirasAsync();

        await using var escopo = factory.CriarEscopo();
        var contas = escopo.ServiceProvider.GetRequiredService<IMovimentacaoContas>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => contas.DebitarAsync(Movimento(a, 1m, OrigemId.De(Guid.CreateVersion7())), Ct));
    }

    [Fact]
    public async Task Abertura_ComoMovimentacao_ErroDeProgramacao()
    {
        var (a, _) = await DuasCarteirasAsync();

        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        var abertura = new Movimentacao(a, 1m, TipoLancamento.Abertura, OrigemId.De(Guid.CreateVersion7()), null, DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<ArgumentException>(() => contas.CreditarAsync(abertura, Ct));
        await unidade.DesfazerAsync(Ct);
    }

    [Fact]
    public async Task Bloquear_DevolveSoAsExistentes_EmOrdemDeIdentificador()
    {
        var (a, b) = await DuasCarteirasAsync();

        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        var bloqueadas = await contas.BloquearAsync([b, CarteiraId.De(Guid.CreateVersion7()), a], Ct);
        await unidade.DesfazerAsync(Ct);

        Assert.Equal(new[] { a, b }.OrderBy(c => c.Valor), bloqueadas.Select(c => c.CarteiraId));
    }

    private static (IUnidadeDeTrabalho Unidade, IMovimentacaoContas Contas) Servicos(AsyncServiceScope escopo) =>
        (escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>(), escopo.ServiceProvider.GetRequiredService<IMovimentacaoContas>());

    private static Movimentacao Movimento(CarteiraId carteira, decimal valor, OrigemId origem) =>
        new(carteira, valor, TipoLancamento.Transferencia, origem, "Teste", DateTimeOffset.UtcNow);

    private async Task DebitarEConfirmarAsync(CarteiraId carteira, OrigemId origem)
    {
        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        Assert.True((await contas.DebitarAsync(Movimento(carteira, 1m, origem), Ct)).Sucesso);
        Assert.True((await unidade.ConfirmarAsync(Ct)).Sucesso);
    }

    /// <summary>Duas carteiras PF novas, com o saldo de demonstração (R$ 10,00).</summary>
    private async Task<(CarteiraId A, CarteiraId B)> DuasCarteirasAsync()
    {
        using var client = factory.CreateClient();
        var a = await ApiBank.RegistrarAsync(client, Dados.CadastroPf());
        var b = await ApiBank.RegistrarAsync(client, Dados.CadastroPf());
        return (CarteiraId.De(Guid.Parse(a.GetProperty("carteiraId").GetString()!)), CarteiraId.De(Guid.Parse(b.GetProperty("carteiraId").GetString()!)));
    }

    private async Task<decimal> SaldoAsync(CarteiraId carteira)
    {
        await using var contexto = factory.CriarContextoContas();
        return await contexto.Carteiras.Where(c => c.Id == carteira).Select(c => c.Saldo).SingleAsync(Ct);
    }

    private async Task<int> LancamentosDaOrigemAsync(OrigemId origem)
    {
        await using var contexto = factory.CriarContextoContas();
        return await contexto.Lancamentos.CountAsync(l => l.OrigemId == origem, Ct);
    }
}
