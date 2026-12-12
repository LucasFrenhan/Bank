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

    /// <summary>Débito obrigatório (specs/027-pagamento-parcial-estorno, FR-020; R9; T046): com saldo, sem dívida.</summary>
    [Fact]
    public async Task DebitarOuEndividar_ComSaldo_SemDivida()
    {
        var (a, _) = await DuasCarteirasAsync();

        var resultado = await DebitarOuEndividarAsync(a, 4m, OrigemId.De(Guid.CreateVersion7()));

        Assert.Equal(new ResultadoDebito(4m, 0m), resultado);
        Assert.Equal((6m, 0m), (await SaldoAsync(a), await DividaAbertaAsync(a)));
    }

    [Fact]
    public async Task DebitarOuEndividar_SaldoParcial_DebitaOSaldoEDeixaDividaDoResto()
    {
        var (a, _) = await DuasCarteirasAsync();
        var origem = OrigemId.De(Guid.CreateVersion7());

        var resultado = await DebitarOuEndividarAsync(a, 15.50m, origem);

        Assert.Equal(new ResultadoDebito(10m, 5.50m), resultado);
        Assert.Equal((0m, 5.50m), (await SaldoAsync(a), await DividaAbertaAsync(a)));
        await using var contexto = factory.CriarContextoContas();
        var lancamento = await contexto.Lancamentos.SingleAsync(l => l.OrigemId == origem, Ct);
        Assert.Equal((TipoLancamento.EstornoCompra, DirecaoLancamento.Saida, 10m, TipoOrigem.Estorno), (lancamento.Tipo, lancamento.Direcao, lancamento.Valor, lancamento.TipoOrigem));
        var divida = await contexto.Dividas.SingleAsync(d => d.CarteiraId == a, Ct);
        Assert.Equal((TipoOrigem.Estorno, origem, 5.50m), (divida.TipoOrigem, divida.OrigemId, divida.ValorOriginal));
    }

    [Fact]
    public async Task DebitarOuEndividar_SaldoZero_SoDivida_ECreditosQuitamDaMaisAntiga()
    {
        var (a, b) = await DuasCarteirasAsync();
        await DebitarOuEndividarAsync(a, 10m, OrigemId.De(Guid.CreateVersion7())); // zera o saldo
        Assert.Equal(new ResultadoDebito(0m, 3m), await DebitarOuEndividarAsync(a, 3m, OrigemId.De(Guid.CreateVersion7())));
        await DebitarOuEndividarAsync(a, 2m, OrigemId.De(Guid.CreateVersion7()));
        Assert.Equal(5m, await DividaAbertaAsync(a));

        // Crédito de 4: quita a primeira (3) e paga 1 da segunda; nada sobra no saldo.
        await CreditarAsync(a, 4m, OrigemId.De(Guid.CreateVersion7()));
        Assert.Equal((0m, 1m), (await SaldoAsync(a), await DividaAbertaAsync(a)));

        // Crédito de 5: quita a segunda (1) e sobra 4 no saldo.
        await CreditarAsync(a, 5m, OrigemId.De(Guid.CreateVersion7()));
        Assert.Equal((4m, 0m), (await SaldoAsync(a), await DividaAbertaAsync(a)));

        await using var contexto = factory.CriarContextoContas();
        var quitacoes = await contexto.Lancamentos.Where(l => l.CarteiraId == a && l.Tipo == TipoLancamento.QuitacaoDivida).OrderBy(l => l.CriadoEm).ToListAsync(Ct);
        Assert.Equal([1m, 1m, 3m], quitacoes.Select(l => l.Valor).Order()); // as duas do mesmo crédito têm o mesmo instante
        Assert.All(quitacoes, l => Assert.Equal((DirecaoLancamento.Saida, TipoOrigem.Divida), (l.Direcao, l.TipoOrigem)));
        Assert.Equal(3, await contexto.PagamentosDivida.CountAsync(p => contexto.Dividas.Any(d => d.Id == p.DividaId && d.CarteiraId == a), Ct));
        Assert.All(await contexto.Dividas.Where(d => d.CarteiraId == a).ToListAsync(Ct), d => Assert.NotNull(d.QuitadaEm));
        Assert.Equal(0m, await ApiTransferencias.DiferencaSaldoRazaoAsync(factory, a.Valor));
        Assert.Equal(10m, await SaldoAsync(b)); // a outra carteira não muda
    }

    [Fact]
    public async Task Credito_SemDivida_Inalterado()
    {
        var (a, _) = await DuasCarteirasAsync();

        await CreditarAsync(a, 2m, OrigemId.De(Guid.CreateVersion7()));

        Assert.Equal(12m, await SaldoAsync(a));
        await using var contexto = factory.CriarContextoContas();
        Assert.False(await contexto.Lancamentos.AnyAsync(l => l.CarteiraId == a && l.Tipo == TipoLancamento.QuitacaoDivida, Ct));
    }

    [Fact]
    public async Task QuitacaoDivida_ComoMovimentacao_ErroDeProgramacao()
    {
        var (a, _) = await DuasCarteirasAsync();

        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        var quitacao = new Movimentacao(a, 1m, TipoLancamento.QuitacaoDivida, OrigemId.De(Guid.CreateVersion7()), null, DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<ArgumentException>(() => contas.DebitarAsync(quitacao, Ct));
        await unidade.DesfazerAsync(Ct);
    }

    [Fact]
    public async Task DebitarOuEndividar_MesmaOrigem_Duplicidade()
    {
        var (a, _) = await DuasCarteirasAsync();
        var origem = OrigemId.De(Guid.CreateVersion7());
        await DebitarOuEndividarAsync(a, 12m, origem);

        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        await contas.DebitarOuEndividarAsync(Estorno(a, 12m, origem), Ct);
        var confirmacao = await unidade.ConfirmarAsync(Ct);

        Assert.False(confirmacao.Sucesso);
        Assert.Equal((0m, 2m), (await SaldoAsync(a), await DividaAbertaAsync(a)));
    }

    private static Movimentacao Estorno(CarteiraId carteira, decimal valor, OrigemId origem) =>
        new(carteira, valor, TipoLancamento.EstornoCompra, origem, "Estorno", DateTimeOffset.UtcNow);

    private async Task<ResultadoDebito> DebitarOuEndividarAsync(CarteiraId carteira, decimal valor, OrigemId origem)
    {
        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        var resultado = await contas.DebitarOuEndividarAsync(Estorno(carteira, valor, origem), Ct);
        Assert.True((await unidade.ConfirmarAsync(Ct)).Sucesso);
        return resultado;
    }

    private async Task CreditarAsync(CarteiraId carteira, decimal valor, OrigemId origem)
    {
        await using var escopo = factory.CriarEscopo();
        var (unidade, contas) = Servicos(escopo);
        await unidade.IniciarAsync(Ct);
        await contas.CreditarAsync(new Movimentacao(carteira, valor, TipoLancamento.DevolucaoEstorno, origem, "Devolução", DateTimeOffset.UtcNow), Ct);
        Assert.True((await unidade.ConfirmarAsync(Ct)).Sucesso);
    }

    private async Task<decimal> DividaAbertaAsync(CarteiraId carteira)
    {
        await using var contexto = factory.CriarContextoContas();
        return await contexto.Dividas.Where(d => d.CarteiraId == carteira).SumAsync(d => d.ValorRestante, Ct);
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
