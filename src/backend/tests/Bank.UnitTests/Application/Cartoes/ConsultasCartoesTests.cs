using Bank.Modulos.Identidade.Contratos;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>Cartão ativo para a cobrança direcionada (specs/028-notificacoes-clientes, contrato 1.3.0; R5; T050).</summary>
public sealed class ConsultasCartoesTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Ativo_DentroDaValidade_Verdadeiro()
    {
        var (pf, _, _) = _banco.CriarPfComCartao();

        Assert.True(await _banco.Bandeiras.PossuiCartaoAtivoAsync(pf.Id, Ct));
    }

    [Fact]
    public async Task SemCartao_OuPendenteDeRegistro_Falso()
    {
        var semCartao = _banco.CriarPf();
        var (pendente, _, _) = _banco.CriarPfComCartao(ativo: false, documento: "39053344705");

        Assert.False(await _banco.Bandeiras.PossuiCartaoAtivoAsync(semCartao.Id, Ct));
        Assert.False(await _banco.Bandeiras.PossuiCartaoAtivoAsync(pendente.Id, Ct));
        Assert.False(await _banco.Bandeiras.PossuiCartaoAtivoAsync(UsuarioId.Novo(CartoesDeTeste.Agora), Ct));
    }

    [Fact]
    public async Task Vencido_NoDiaDeBrasilia_Falso()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        var validade = cartao.Validade;

        // Último instante do mês da validade em Brasília: ainda válido; no dia seguinte, vencido.
        var primeiroDoMesSeguinte = new DateTimeOffset(validade.Ano, validade.Mes, 1, 3, 0, 0, TimeSpan.Zero).AddMonths(1);
        _banco.Relogio.Agora = primeiroDoMesSeguinte.AddSeconds(-1);
        Assert.True(await _banco.Bandeiras.PossuiCartaoAtivoAsync(pf.Id, Ct));

        _banco.Relogio.Agora = primeiroDoMesSeguinte;
        Assert.False(await _banco.Bandeiras.PossuiCartaoAtivoAsync(pf.Id, Ct));
    }
}
