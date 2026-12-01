using Microsoft.Extensions.DependencyInjection;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Bank.UnitTests.ErrorHandling;

/// <summary>Tradução comum de Resultado em ProblemDetails (specs/018-modulo-identidade, research R10).</summary>
public class ResultadoHttpTests
{
    private static readonly TitulosProblema Titulos = new(new Dictionary<string, string> { ["regra-x"] = "Regra X" });

    [Fact]
    public void Validacao_ViraValidationProblemPorCampo()
    {
        var resultado = Resultado.Falha([Erro.Validacao("email", "Obrigatório."), Erro.Validacao("email", "Inválido."), Erro.Validacao("senha", "Curta.")]);

        var problema = Assert.IsType<ValidationProblem>(resultado.ParaProblema(Titulos)).ProblemDetails;

        Assert.Equal(400, problema.Status);
        Assert.Equal("urn:bank:problema:validacao", problema.Type);
        Assert.Equal("Dados inválidos", problema.Title);
        Assert.Equal(["Obrigatório.", "Inválido."], problema.Errors["email"]);
        Assert.Equal(["Curta."], problema.Errors["senha"]);
    }

    [Theory]
    [InlineData(TipoErro.Conflito, 409)]
    [InlineData(TipoErro.NaoAutorizado, 401)]
    [InlineData(TipoErro.NaoEncontrado, 404)]
    [InlineData(TipoErro.RegraDeNegocio, 422)]
    public void StatusPorTipo(TipoErro tipo, int status)
    {
        var problema = Assert.IsType<ProblemHttpResult>(Resultado.Falha(new Erro("regra-x", "Detalhe.", tipo)).ParaProblema(Titulos)).ProblemDetails;

        Assert.Equal(status, problema.Status);
        Assert.Equal("urn:bank:problema:regra-x", problema.Type);
        Assert.Equal("Regra X", problema.Title);
        Assert.Equal("Detalhe.", problema.Detail);
    }

    [Fact]
    public void CodigoSemTitulo_UsaOProprioCodigo()
    {
        var problema = Assert.IsType<ProblemHttpResult>(Resultado.Falha(new Erro("sem-titulo", "D.", TipoErro.Conflito)).ParaProblema(Titulos)).ProblemDetails;

        Assert.Equal("sem-titulo", problema.Title);
    }

    [Fact]
    public void Detalhes_ViramExtensoes()
    {
        var erro = new Erro("regra-x", "D.", TipoErro.RegraDeNegocio, Detalhes: new Dictionary<string, object?> { ["limite"] = 10m });

        var problema = Assert.IsType<ProblemHttpResult>(Resultado.Falha(erro).ParaProblema(Titulos)).ProblemDetails;

        Assert.Equal(10m, problema.Extensions["limite"]);
    }

    [Fact]
    public void Sucesso_NaoEhConvertido() =>
        Assert.Throws<InvalidOperationException>(() => Resultado.Ok().ParaProblema(Titulos));

    [Fact]
    public async Task Indisponivel_503ComRetryAfter5()
    {
        var resultado = Resultado.Falha(Erro.Indisponivel("servico-x-indisponivel", "Serviço fora."));

        var http = resultado.ParaProblema(new TitulosProblema(new Dictionary<string, string> { ["servico-x-indisponivel"] = "Serviço X indisponível" }));

        var comNovaTentativa = Assert.IsType<ProblemaComNovaTentativa>(http);
        Assert.Equal(503, comNovaTentativa.StatusCode);
        Assert.Equal("urn:bank:problema:servico-x-indisponivel", comNovaTentativa.Value!.Type);
        Assert.Equal("Serviço X indisponível", comNovaTentativa.Value.Title);

        var contexto = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider(),
        };
        contexto.Response.Body = new MemoryStream();
        await http.ExecuteAsync(contexto);

        Assert.Equal(503, contexto.Response.StatusCode);
        Assert.Equal("5", contexto.Response.Headers.RetryAfter.ToString());
        Assert.StartsWith("application/problem+json", contexto.Response.ContentType, StringComparison.Ordinal);
    }
}
