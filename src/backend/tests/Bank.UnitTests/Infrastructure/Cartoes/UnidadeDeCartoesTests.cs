using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia.Configuracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.UnitTests.Infrastructure.Cartoes;

/// <summary>
/// Adaptador de Cartões sobre a unidade genérica (specs/021-modulo-cartoes, research R12): as traduções de restrições de
/// cartão, autorização e fatura que eram de <see cref="UnidadeDeTrabalhoNucleoTests"/>.
/// </summary>
public class UnidadeDeCartoesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> Traducoes => new()
    {
        { AutorizacaoCartaoConfiguracao.IndiceChave, nameof(ResultadoGravacaoCartoes.ChaveDuplicada) },
        { FaturaConfiguracao.IndiceChave, nameof(ResultadoGravacaoCartoes.ChaveDuplicada) },
        { CartaoConfiguracao.IndiceUsuario, nameof(ResultadoGravacaoCartoes.CartaoDoUsuarioDuplicado) },
        { CartaoConfiguracao.IndiceImpressaoDigital, nameof(ResultadoGravacaoCartoes.NumeroDeCartaoDuplicado) },
    };

    [Theory]
    [MemberData(nameof(Traducoes))]
    public async Task Confirmar_TraduzADuplicidadeEsperada(string restricao, string esperado)
    {
        var unidade = new UnidadeDeCartoes(new UnidadeFalsa(Confirmacao.Duplicidade(restricao)));

        Assert.Equal(esperado, (await unidade.ConfirmarAsync(Ct)).ToString());
    }

    [Fact]
    public async Task Confirmar_ComRestricaoDesconhecida_LancaComONome()
    {
        var unidade = new UnidadeDeCartoes(new UnidadeFalsa(Confirmacao.Duplicidade("ux_recebiveis_chave")));

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() => unidade.ConfirmarAsync(Ct));
        Assert.Contains("ux_recebiveis_chave", excecao.Message, StringComparison.Ordinal);
    }

    private sealed class UnidadeFalsa(Confirmacao resultado) : IUnidadeDeTrabalho
    {
        public Task IniciarAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Confirmacao> ConfirmarAsync(CancellationToken cancellationToken) => Task.FromResult(resultado);

        public Task DesfazerAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
