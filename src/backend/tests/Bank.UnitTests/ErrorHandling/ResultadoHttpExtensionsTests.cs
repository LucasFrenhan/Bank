using Bank.Api.ErrorHandling;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Transferencias.Domain;
using Bank.SharedKernel;
using Bank.SharedKernel.Web;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Bank.UnitTests.ErrorHandling;

/// <summary>Detalhes do erro viram extensões do ProblemDetails (specs/009-limite-transferencia, R5).</summary>
public class ResultadoHttpExtensionsTests
{
    // Título de limite-excedido publicado pelo módulo Transferências (specs/020-modulo-transferencias, research R7).
    [Fact]
    public void LimiteExcedido_ViraProblemaComExtensoes()
    {
        var resultado = Resultado.Falha(ErrosTransferencia.LimiteExcedido(TipoLimite.Diario, 2000.00m, 500.00m));

        var problema = Assert.IsType<ProblemHttpResult>(resultado.ParaProblema(ErrosTransferencia.Titulos)).ProblemDetails;

        Assert.Equal(422, problema.Status);
        Assert.Equal("urn:bank:problema:limite-excedido", problema.Type);
        Assert.Equal("Limite de transferência excedido", problema.Title);
        Assert.Equal("O valor passa do limite diário de transferências.", problema.Detail);
        Assert.Equal("Diario", problema.Extensions["tipoLimite"]);
        Assert.Equal(2000.00m, problema.Extensions["limite"]);
        Assert.Equal(500.00m, problema.Extensions["valorDisponivel"]);
    }

    [Fact]
    public void ErroSemDetalhes_SemExtensoesExtras()
    {
        var resultado = Resultado.Falha(ErrosContas.SaldoInsuficiente);

        var problema = Assert.IsType<ProblemHttpResult>(resultado.ParaProblema(ErrosContas.Titulos)).ProblemDetails;

        Assert.Equal("urn:bank:problema:saldo-insuficiente", problema.Type);
        Assert.Empty(problema.Extensions);
    }
}
