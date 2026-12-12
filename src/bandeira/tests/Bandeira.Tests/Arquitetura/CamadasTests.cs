using System.Reflection;
using Assembly = System.Reflection.Assembly;
using Type = System.Type;
using ArchUnitNET.Domain;
using ArchUnitNET.Fluent.Syntax.Elements.Types;
using ArchUnitNET.Loader;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Bandeira.Tests.Arquitetura;

/// <summary>
/// Camadas da bandeira por namespace num projeto só (constituição, Princípio II; specs/025-bandeira-externa, R2), e
/// nenhuma referência ao Bank (RN-01). Uma regra por teste para mensagens de falha claras.
/// </summary>
public class CamadasTests
{
    private const string Domain = @"^Bandeira\.Api\.Domain(\..*)?$";
    private const string Application = @"^Bandeira\.Api\.Application(\..*)?$";
    private const string Infrastructure = @"^Bandeira\.Api\.Infrastructure(\..*)?$";
    private const string Persistencia = @"^Bandeira\.Api\.Infrastructure\.Persistencia(\..*)?$";
    private const string Endpoints = @"^Bandeira\.Api\.Endpoints(\..*)?$";
    private const string EntityFrameworkCore = @"^Microsoft\.EntityFrameworkCore(\..*)?$";
    private const string AspNetCore = @"^Microsoft\.AspNetCore(\..*)?$";
    private const string Npgsql = @"^Npgsql(\..*)?$";

    private static readonly Assembly Api = typeof(Program).Assembly;

    private static readonly Architecture Arquitetura = new ArchLoader().LoadAssemblies(Api).Build();

    [Fact]
    public void Domain_NaoDependeDasOutrasCamadasNemDeFramework()
    {
        AssertSemViolacoes(Types().That().ResideInNamespaceMatching(Domain)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(
                string.Join('|', Application, Infrastructure, Endpoints, EntityFrameworkCore, AspNetCore, Npgsql)));
    }

    [Fact]
    public void Application_NaoDependeDeInfrastructureNemDeEndpoints()
    {
        AssertSemViolacoes(Types().That().ResideInNamespaceMatching(Application)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(
                string.Join('|', Infrastructure, Endpoints, EntityFrameworkCore, AspNetCore, Npgsql)));
    }

    [Fact]
    public void Endpoints_NaoUsamDbContextNemPersistencia()
    {
        AssertSemViolacoes(Types().That().ResideInNamespaceMatching(Endpoints)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(string.Join('|', Persistencia, EntityFrameworkCore, Npgsql)));
    }

    [Fact]
    public void NenhumAssembly_ReferenciaOBank()
    {
        var referencias = Api.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty)
            .Concat(typeof(CamadasTests).Assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty))
            .Where(nome => nome.StartsWith("Bank", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(referencias);
    }

    [Fact]
    public void Domain_UsaIdentificadoresTipados_NuncaGuidCru()
    {
        const BindingFlags propriedades = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var violacoes = Api.GetTypes()
            .Where(t => t.Namespace?.StartsWith("Bandeira.Api.Domain", StringComparison.Ordinal) == true)
            .SelectMany(t => t.GetProperties(propriedades).Select(p => (Tipo: t, Propriedade: p)))
            .Where(x => x.Propriedade.Name.EndsWith("Id", StringComparison.Ordinal)
                && (Nullable.GetUnderlyingType(x.Propriedade.PropertyType) ?? x.Propriedade.PropertyType) is var tipo
                && (tipo == typeof(Guid) || !ImplementaIdentificador(tipo)))
            .Select(x => $"{x.Tipo.Name}.{x.Propriedade.Name}")
            .ToList();

        Assert.True(violacoes.Count == 0, "Use IIdentificador<T> em: " + string.Join(", ", violacoes));
    }

    [Fact]
    public void Identificadores_SaoReadonlyRecordStruct()
    {
        var identificadores = Api.GetTypes().Where(ImplementaIdentificador).ToList();

        Assert.Equal(6, identificadores.Count); // + estorno, aviso de estorno e liberação (specs/027-pagamento-parcial-estorno)
        Assert.All(identificadores, tipo =>
        {
            Assert.True(tipo.IsValueType, tipo.Name);
            Assert.NotNull(tipo.GetMethod("PrintMembers", BindingFlags.Instance | BindingFlags.NonPublic));
        });
    }

    [Fact]
    public void Regras_NaoSaoVazias_CadaCamadaPossuiTipos()
    {
        foreach (var camada in new[] { Domain, Application, Infrastructure, Endpoints })
        {
            Assert.NotEmpty(Types().That().ResideInNamespaceMatching(camada).GetObjects(Arquitetura));
        }
    }

    private static bool ImplementaIdentificador(Type tipo) =>
        tipo.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition().FullName == "Bandeira.Api.Domain.Comum.IIdentificador`1");

    private static void AssertSemViolacoes(TypesShouldConjunction regra)
    {
        var violacoes = regra.Evaluate(Arquitetura)
            .Where(resultado => !resultado.Passed)
            .Select(resultado => resultado.Description)
            .ToList();

        Assert.True(violacoes.Count == 0, $"{regra.Description}{Environment.NewLine}{string.Join(Environment.NewLine, violacoes)}");
    }
}
