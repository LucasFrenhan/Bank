using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Infrastructure.Persistencia;
using Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Configuracoes;
using Bank.SharedKernel.Aplicacao;

namespace Bank.UnitTests.Infrastructure.Cobrancas;

/// <summary>
/// Adaptador de Cobranças sobre a unidade genérica (specs/018-modulo-identidade, research R3;
/// contracts/unidade-de-trabalho.md, tabela de tradução; specs/022-modulo-cobrancas, research R6). As restrições
/// próprias de Cartões são traduzidas por <see cref="Cartoes.UnidadeDeCartoesTests"/> (specs/021-modulo-cartoes, research R12).
/// </summary>
public class UnidadeDeCobrancasTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> Traducoes => new()
    {
        { RestricoesCartoes.IndicePagamentoAprovado, nameof(ResultadoGravacao.ChaveDuplicada) }, // pelo contrato de Cartões (spec 021, FR-019)
        { RecebivelConfiguracao.IndiceChave, nameof(ResultadoGravacao.ChaveDuplicada) },
        { CobrancaConfiguracao.IndiceCodigo, nameof(ResultadoGravacao.CodigoDeCobrancaDuplicado) },
    };

    [Theory]
    [MemberData(nameof(Traducoes))]
    public async Task Confirmar_TraduzADuplicidadeEsperada(string restricao, string esperado)
    {
        var unidade = new UnidadeDeCobrancas(new UnidadeFalsa(Confirmacao.Duplicidade(restricao)));

        Assert.Equal(esperado, (await unidade.ConfirmarAsync(Ct)).ToString());
    }

    [Fact]
    public async Task Confirmar_ComSucesso_DevolveOk()
    {
        var unidade = new UnidadeDeCobrancas(new UnidadeFalsa(Confirmacao.Ok));

        Assert.Equal(ResultadoGravacao.Ok, await unidade.ConfirmarAsync(Ct));
    }

    [Fact]
    public async Task Confirmar_ComRestricaoDesconhecida_LancaComONome()
    {
        var unidade = new UnidadeDeCobrancas(new UnidadeFalsa(Confirmacao.Duplicidade("ux_outra")));

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() => unidade.ConfirmarAsync(Ct));
        Assert.Contains("ux_outra", excecao.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IniciarEDesfazer_SaoRepassados()
    {
        var falsa = new UnidadeFalsa(Confirmacao.Ok);
        var unidade = new UnidadeDeCobrancas(falsa);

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
