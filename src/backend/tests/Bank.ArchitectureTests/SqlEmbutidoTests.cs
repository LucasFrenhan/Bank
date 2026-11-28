using Bank.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;

namespace Bank.ArchitectureTests;

/// <summary>
/// SQL puro só em arquivos <c>.sql</c> embutidos em <c>Persistencia/Sql</c> (constituição
/// v1.1.0; specs/006-transferencias, data-model).
/// </summary>
public class SqlEmbutidoTests
{
    public static TheoryData<string> Arquivos() =>
    [
        "Procedures/ImpedirAlteracaoDeRegistrosImutaveis.sql",
        "Procedures/RemoverImpedimentoDeAlteracao.sql",
        "Consultas/BloquearCarteirasParaTransferencia.sql",
        "Consultas/CarteirasSemAbertura.sql",
        "Consultas/InserirLancamentoDeAbertura.sql",
        "Procedures/ImpedirAlteracaoDeRegistrosDeCartao.sql",
        "Procedures/RemoverImpedimentoDeRegistrosDeCartao.sql",
        "Consultas/BloquearCobranca.sql",
        "Consultas/BloquearCartao.sql",
        "Consultas/BloquearRecebivel.sql",
    ];

    [Theory]
    [MemberData(nameof(Arquivos))]
    public void ArquivoSql_EstaEmbutidoEPodeSerLido(string caminho)
    {
        Assert.Contains(caminho, SqlEmbutido.Disponiveis());
        Assert.StartsWith("-- Origem:", SqlEmbutido.Ler(caminho), StringComparison.Ordinal);
    }

    /// <summary>SQL do módulo Identidade, no assembly dele e só do schema identidade (specs/018-modulo-identidade, R12).</summary>
    [Fact]
    public void ModuloIdentidade_ArquivoSqlEstaEmbutidoEPodeSerLido()
    {
        Assert.Equal(["Consultas/BloquearSessao.sql"], SqlIdentidade.Disponiveis());
        Assert.StartsWith("-- Origem:", SqlIdentidade.Ler("Consultas/BloquearSessao.sql"), StringComparison.Ordinal);
    }

    [Fact]
    public void ArquivoInexistente_FalhaComMensagemClara()
    {
        var erro = Assert.Throws<InvalidOperationException>(() => SqlEmbutido.Ler("Consultas/NaoExiste.sql"));
        Assert.Contains("Consultas/NaoExiste.sql", erro.Message, StringComparison.Ordinal);
    }
}
