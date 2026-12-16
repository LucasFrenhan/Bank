using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Cobrancas.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Identidade.Infrastructure.Persistencia;
using Bank.Modulos.Transferencias.Infrastructure.Persistencia;

namespace Bank.ArchitectureTests;

/// <summary>
/// SQL puro só em arquivos <c>.sql</c> embutidos em <c>Persistencia/Sql</c> (constituição
/// v1.1.0; specs/006-transferencias, data-model).
/// </summary>
public class SqlEmbutidoTests
{
    /// <summary>SQL do bloco de mensageria, dono do outbox (specs/024-remover-nucleo-antigo, research R3 e R7).</summary>
    public static TheoryData<string> Arquivos() =>
    [
        "Consultas/ExisteHistoricoDoNucleoAntigo.sql",
        "Consultas/LerHistoricoDoNucleoAntigo.sql",
        "Consultas/RegistrarEventoProcessado.sql",
        "Consultas/ReservarEventosPendentes.sql",
        "Migracoes/AssumirOutboxDoNucleoAntigo.sql",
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

    /// <summary>SQL do módulo Contas, no assembly dele (specs/019-modulo-contas, R14).</summary>
    [Fact]
    public void ModuloContas_ArquivosSqlEstaoEmbutidosEPodemSerLidos()
    {
        string[] esperados =
        [
            "Consultas/BloquearCarteiras.sql", "Consultas/CarteirasSemAbertura.sql", "Consultas/InserirLancamentoDeAbertura.sql",
            "Consultas/ObterProximoNumeroConta.sql", "Procedures/CriarFuncaoDigitoConta.sql", "Procedures/ProtegerLancamentosEmContas.sql",
            "Procedures/RemoverFuncoesDeContas.sql",
        ];

        Assert.Equal(esperados, SqlContas.Disponiveis().Order(StringComparer.Ordinal));
        Assert.All(esperados, caminho => Assert.StartsWith("-- Origem:", SqlContas.Ler(caminho), StringComparison.Ordinal));
    }

    /// <summary>SQL do módulo Transferências, no assembly dele (specs/020-modulo-transferencias, R11).</summary>
    [Fact]
    public void ModuloTransferencias_ArquivosSqlEstaoEmbutidosEPodemSerLidos()
    {
        string[] esperados = ["Procedures/ProtegerTransferencias.sql", "Procedures/RemoverFuncaoDeTransferencias.sql"];

        Assert.Equal(esperados, SqlTransferencias.Disponiveis().Order(StringComparer.Ordinal));
        Assert.All(esperados, caminho => Assert.StartsWith("-- Origem:", SqlTransferencias.Ler(caminho), StringComparison.Ordinal));
    }

    /// <summary>SQL do módulo Cartões, no assembly dele e só das tabelas de Cartões (specs/021-modulo-cartoes, R16, R17).</summary>
    [Fact]
    public void ModuloCartoes_ArquivosSqlEstaoEmbutidosEPodemSerLidos()
    {
        string[] esperados =
        [
            "Consultas/BloquearCartao.sql",
            "Procedures/MigrarCartoesParaBandeira.sql", // specs/025-bandeira-externa, T055
            "Procedures/PreencherFaturasPagamentoParcial.sql", // specs/027-pagamento-parcial-estorno, T012
            "Procedures/PreencherTotaisParcelamento.sql", // specs/026-parcelamento-compras, T020
            "Procedures/ProtegerRegistrosDeCartao.sql",
            "Procedures/RemoverFuncaoDeCartoes.sql",
        ];

        Assert.Equal(esperados, SqlCartoes.Disponiveis().Order(StringComparer.Ordinal));
        Assert.All(esperados, caminho => Assert.StartsWith("-- Origem:", SqlCartoes.Ler(caminho), StringComparison.Ordinal));
    }

    /// <summary>SQL do módulo Cobranças, no assembly dele e só das tabelas de Cobranças (specs/022-modulo-cobrancas, R7).</summary>
    [Fact]
    public void ModuloCobrancas_ArquivosSqlEstaoEmbutidosEPodemSerLidos()
    {
        string[] esperados =
        [
            "Consultas/BloquearCobranca.sql",
            "Consultas/BloquearRecebivel.sql",
            "Consultas/BloquearRecebivelDaCobranca.sql",
            "Procedures/PreencherValidadeCobrancas.sql", // specs/030-cobrancas-recebidas, T013
            "Procedures/ReverterCobrancasRecebidas.sql", // specs/030-cobrancas-recebidas, T013
        ];

        Assert.Equal(esperados, SqlCobrancas.Disponiveis().Order(StringComparer.Ordinal));
        Assert.All(esperados, caminho => Assert.StartsWith("-- Origem:", SqlCobrancas.Ler(caminho), StringComparison.Ordinal));
    }

    [Fact]
    public void ArquivoInexistente_FalhaComMensagemClara()
    {
        var erro = Assert.Throws<InvalidOperationException>(() => SqlEmbutido.Ler("Consultas/NaoExiste.sql"));
        Assert.Contains("Consultas/NaoExiste.sql", erro.Message, StringComparison.Ordinal);
    }
}
