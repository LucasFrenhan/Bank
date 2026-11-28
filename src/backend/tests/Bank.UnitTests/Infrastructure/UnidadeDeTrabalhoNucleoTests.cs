using Bank.Application.Abstracoes;
using Bank.Infrastructure.Persistencia;
using Bank.Infrastructure.Persistencia.Configuracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.UnitTests.Infrastructure;

/// <summary>
/// Adaptador do núcleo antigo sobre a unidade genérica (specs/018-modulo-identidade, research R3;
/// contracts/unidade-de-trabalho.md, tabela de tradução).
/// </summary>
public class UnidadeDeTrabalhoNucleoTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, ResultadoGravacao> Traducoes => new()
    {
        { AutorizacaoCartaoConfiguracao.IndiceChave, ResultadoGravacao.ChaveDuplicada },
        { FaturaConfiguracao.IndiceChave, ResultadoGravacao.ChaveDuplicada },
        { RecebivelConfiguracao.IndiceChave, ResultadoGravacao.ChaveDuplicada },
        { CartaoConfiguracao.IndiceUsuario, ResultadoGravacao.CartaoDoUsuarioDuplicado },
        { CartaoConfiguracao.IndiceImpressaoDigital, ResultadoGravacao.NumeroDeCartaoDuplicado },
        { CobrancaConfiguracao.IndiceCodigo, ResultadoGravacao.CodigoDeCobrancaDuplicado },
    };

    [Theory]
    [MemberData(nameof(Traducoes))]
    public async Task Confirmar_TraduzADuplicidadeEsperada(string restricao, ResultadoGravacao esperado)
    {
        var unidade = new UnidadeDeTrabalho(new UnidadeFalsa(Confirmacao.Duplicidade(restricao)));

        Assert.Equal(esperado, await unidade.ConfirmarAsync(Ct));
    }

    [Fact]
    public async Task Confirmar_ComSucesso_DevolveOk()
    {
        var unidade = new UnidadeDeTrabalho(new UnidadeFalsa(Confirmacao.Ok));

        Assert.Equal(ResultadoGravacao.Ok, await unidade.ConfirmarAsync(Ct));
    }

    [Fact]
    public async Task Confirmar_ComRestricaoDesconhecida_LancaComONome()
    {
        var unidade = new UnidadeDeTrabalho(new UnidadeFalsa(Confirmacao.Duplicidade("ux_outra")));

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() => unidade.ConfirmarAsync(Ct));
        Assert.Contains("ux_outra", excecao.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IniciarEDesfazer_SaoRepassados()
    {
        var falsa = new UnidadeFalsa(Confirmacao.Ok);
        var unidade = new UnidadeDeTrabalho(falsa);

        await unidade.IniciarAsync(Ct);
        await unidade.DesfazerAsync(Ct);

        Assert.Equal(["iniciar", "desfazer"], falsa.Chamadas);
    }

    private sealed class UnidadeFalsa(Confirmacao resultado) : IUnidadeDeTrabalho
    {
        public List<string> Chamadas { get; } = [];

        public Task IniciarAsync(CancellationToken cancellationToken)
        {
            Chamadas.Add("iniciar");
            return Task.CompletedTask;
        }

        public Task<Confirmacao> ConfirmarAsync(CancellationToken cancellationToken)
        {
            Chamadas.Add("confirmar");
            return Task.FromResult(resultado);
        }

        public Task DesfazerAsync(CancellationToken cancellationToken)
        {
            Chamadas.Add("desfazer");
            return Task.CompletedTask;
        }
    }
}
