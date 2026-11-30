using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Syntax.Elements.Types;
using ArchUnitNET.Loader;
using Bank.Api.Endpoints;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Bank.ArchitectureTests;

/// <summary>
/// Regras dos hosts (constituição, Princípio II; specs/002-setup-api, R9; specs/010-mensageria-rabbitmq, R1): eles são
/// raízes de composição e não acessam banco nem broker diretamente. As camadas de cada módulo são verificadas pelas
/// regras de fronteira (MOD-04); as camadas globais do núcleo antigo saíram com ele (specs/024-remover-nucleo-antigo,
/// research R11). Uma regra por teste para mensagens de falha claras.
/// </summary>
public class LayerDependencyTests
{
    private static readonly Architecture Arquitetura = new ArchLoader()
        .LoadAssemblies(
            typeof(Bank.SharedKernel.Mensageria.RegistroMensageria).Assembly,
            typeof(HealthEndpoints).Assembly,
            typeof(Bank.Worker.WorkerAssemblyMarker).Assembly,
            typeof(Bank.SharedKernel.Dinheiro).Assembly,
            typeof(Bank.SharedKernel.Infrastructure.Persistencia.IdentificadorConverter<>).Assembly)
        .Build();

    private const string EntityFrameworkCore = @"^Microsoft\.EntityFrameworkCore(\..*)?$";
    private const string Npgsql = @"^Npgsql(\..*)?$";
    private const string RabbitMq = @"^RabbitMQ\.Client(\..*)?$";
    private const string Mensageria = @"^Bank\.SharedKernel\.Mensageria(\..*)?$";

    [Fact]
    public void Endpoints_NaoAcessamInfraestruturaNemDbContext()
    {
        var regra = Types().That().ResideInNamespaceMatching(@"^Bank\.Api\.Endpoints(\..*)?$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(Mensageria + "|" + EntityFrameworkCore);

        AssertSemViolacoes(regra);
    }

    [Fact]
    public void Endpoints_NaoAcessamODriverDoBanco()
    {
        var regra = Types().That().ResideInNamespaceMatching(@"^Bank\.Api\.Endpoints(\..*)?$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(Npgsql);

        AssertSemViolacoes(regra);
    }

    [Fact]
    public void Camadas_NaoDependemDoWorker()
    {
        var regra = Types().That().ResideInNamespaceMatching(@"^Bank\.(Api|SharedKernel)(\..*)?$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^Bank\.Worker(\..*)?$");

        AssertSemViolacoes(regra);
    }

    /// <summary>O Worker só compõe: banco e broker são acessados pelo bloco de mensageria (spec 010, R1; spec 024, R3).</summary>
    [Fact]
    public void Worker_NaoAcessaBancoNemBrokerDiretamente()
    {
        var regra = Types().That().ResideInNamespaceMatching(@"^Bank\.Worker(\..*)?$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(
                EntityFrameworkCore + "|" + Npgsql + "|" + RabbitMq + "|" + @"^Bank\.SharedKernel\.Mensageria\.Persistencia(\..*)?$");

        AssertSemViolacoes(regra);
    }

    [Fact]
    public void Regras_NaoSaoVazias_CadaCamadaPossuiTipos()
    {
        foreach (var camada in new[] { @"^Bank\.Api\.Endpoints$", @"^Bank\.Worker$", @"^Bank\.SharedKernel\.Mensageria$" })
        {
            Assert.NotEmpty(Types().That().ResideInNamespaceMatching(camada).GetObjects(Arquitetura));
        }
    }

    private static void AssertSemViolacoes(TypesShouldConjunction regra)
    {
        var violacoes = regra.Evaluate(Arquitetura)
            .Where(resultado => !resultado.Passed)
            .Select(resultado => resultado.Description)
            .ToList();

        Assert.True(violacoes.Count == 0, $"{regra.Description}{Environment.NewLine}{string.Join(Environment.NewLine, violacoes)}");
    }
}
