using System.Reflection;
using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Bank.ArchitectureTests;

/// <summary>
/// Identificadores tipados (constituição v1.2.0, "Restrições Técnicas"; issue #43): entidades,
/// referências entre agregados e assinaturas da Application usam <see cref="IIdentificador{TSelf}"/>,
/// nunca <see cref="Guid"/> cru, para o compilador recusar um <c>UsuarioId</c> onde se espera um
/// <c>CarteiraId</c>. As fronteiras (HTTP, SQL puro, evento) seguem em <see cref="Guid"/> e não são
/// verificadas aqui.
/// </summary>
public class IdentificadoresTipadosTests
{
    private const BindingFlags Propriedades = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private const BindingFlags MembrosPublicos = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly;

    // Identificadores do Shared Kernel (EventoId; specs/017-modulos-fundacao, R1) e dos módulos (contratos e
    // domínio: UsuarioId, SessaoId, CredencialRenovacaoId; specs/018-modulo-identidade, R14).
    private static readonly Type[] TiposDosModulos = [.. Modulos.CarregadorArquitetura.AssembliesDeModulos().SelectMany(a => a.GetTypes())];

    private static readonly Type[] Identificadores = typeof(IIdentificador<>).Assembly.GetTypes()
        .Concat(TiposDosModulos)
        .Where(ImplementaIdentificador)
        .ToArray();

    [Fact]
    public void Domain_NaoUsaGuidCruComoIdentificador()
    {
        var violacoes = TiposDosModulos.Where(t => t.Namespace?.Contains(".Domain", StringComparison.Ordinal) == true)
            .SelectMany(tipo => tipo.GetProperties(Propriedades).Select(p => (Tipo: tipo, Propriedade: p)))
            .Where(x => TerminaEmId(x.Propriedade.Name) && EhGuid(x.Propriedade.PropertyType))
            .Select(x => $"{x.Tipo.FullName}.{x.Propriedade.Name}")
            .ToList();

        Assert.True(violacoes.Count == 0, "Use um identificador tipado (IIdentificador<T>) em: " + string.Join(", ", violacoes));
    }

    [Fact]
    public void Identificadores_SaoReadonlyRecordStructComNovoUuidV7()
    {
        Assert.NotEmpty(Identificadores);
        var agora = DateTimeOffset.UtcNow;

        var violacoes = new List<string>();
        foreach (var tipo in Identificadores)
        {
            if (!tipo.IsValueType || !tipo.GetCustomAttributes().Any(a => a.GetType().Name == "IsReadOnlyAttribute"))
            {
                violacoes.Add($"{tipo.Name}: não é readonly struct");
            }

            // Todo record struct tem o PrintMembers gerado pelo compilador.
            if (tipo.GetMethod("PrintMembers", BindingFlags.Instance | BindingFlags.NonPublic) is null)
            {
                violacoes.Add($"{tipo.Name}: não é record struct");
            }

            if (GeradosForaDoBank.Contains(tipo.Name))
            {
                continue;
            }

            var novo = tipo.GetMethod("Novo", BindingFlags.Public | BindingFlags.Static, [typeof(DateTimeOffset)]);
            if (novo is null || novo.ReturnType != tipo)
            {
                violacoes.Add($"{tipo.Name}: falta static {tipo.Name} Novo(DateTimeOffset)");
                continue;
            }

            var valor = (Guid)tipo.GetProperty("Valor")!.GetValue(novo.Invoke(null, [agora]))!;
            if (valor.Version != 7)
            {
                violacoes.Add($"{tipo.Name}: Novo gera UUID v{valor.Version}, esperado v7");
            }
        }

        Assert.True(violacoes.Count == 0, string.Join("; ", violacoes));
    }

    /// <summary>Identificadores de Notificações entram na varredura (specs/028-notificacoes-clientes, T004).</summary>
    [Theory]
    [InlineData("NotificacaoAuditoriaId")]
    [InlineData("NotificacaoClienteId")]
    public void Notificacoes_IdentificadoresDescobertos(string nome) =>
        Assert.Contains(Identificadores, t => t.Name == nome && t.Namespace == "Bank.Modulos.Notificacoes.Domain");

    /// <summary>Referência pública de fatura do contrato de Cartões 1.4.0 entra na varredura (specs/029-notificacoes-frontend, T009).</summary>
    [Fact]
    public void Cartoes_ReferenciaFaturaDescoberta() =>
        Assert.Contains(Identificadores, t => t.Name == "ReferenciaFatura" && t.Namespace == "Bank.Modulos.Cartoes.Contratos");

    /// <summary>
    /// Ids gerados por um serviço externo e só guardados pelo Bank (specs/025-bandeira-externa, R3, R4): têm só <c>De</c>,
    /// porque o Bank nunca os cria. Continuam sendo readonly record struct e gravados como <c>uuid</c>.
    /// </summary>
    private static readonly HashSet<string> GeradosForaDoBank =
        [
            "CartaoBandeiraId", "AutorizacaoBandeiraId", "EstornoBandeiraId", "AvisoEstornoBandeiraId", // specs/025 e 027: gerados pela bandeira
            "RecursoNotificacaoId", // specs/028: id do recurso no módulo dono, que vem no evento
        ];

    public static TheoryData<string> Contextos() => ["Bank", "Identidade", "Transferencias", "Cartoes", "Cobrancas", "Notificacoes"];

    [Theory]
    [MemberData(nameof(Contextos))]
    public void Infrastructure_PersisteTodoIdentificadorComoUuid(string nome)
    {
        // Só monta o modelo; não abre conexão. Identidade, Transferências, Cartões, Cobranças e Notificações têm contexto próprio
        // (specs/018-modulo-identidade, R11; specs/020-modulo-transferencias, R10; specs/021-modulo-cartoes, R12;
        // specs/022-modulo-cobrancas, R7; specs/023-modulo-notificacoes, R9).
        using DbContext contexto = nome switch
        {
            "Bank" => new MensageriaDbContext(new DbContextOptionsBuilder<MensageriaDbContext>().UseNpgsql("Host=localhost").Options),
            "Identidade" => new Bank.Modulos.Identidade.Infrastructure.Persistencia.IdentidadeDbContext(
                new DbContextOptionsBuilder<Bank.Modulos.Identidade.Infrastructure.Persistencia.IdentidadeDbContext>().UseNpgsql("Host=localhost").Options),
            "Cartoes" => new Bank.Modulos.Cartoes.Infrastructure.Persistencia.CartoesDbContext(
                new DbContextOptionsBuilder<Bank.Modulos.Cartoes.Infrastructure.Persistencia.CartoesDbContext>().UseNpgsql("Host=localhost").Options),
            "Cobrancas" => new Bank.Modulos.Cobrancas.Infrastructure.Persistencia.CobrancasDbContext(
                new DbContextOptionsBuilder<Bank.Modulos.Cobrancas.Infrastructure.Persistencia.CobrancasDbContext>().UseNpgsql("Host=localhost").Options),
            "Notificacoes" => new Bank.Modulos.Notificacoes.Infrastructure.Persistencia.NotificacoesDbContext(
                new DbContextOptionsBuilder<Bank.Modulos.Notificacoes.Infrastructure.Persistencia.NotificacoesDbContext>().UseNpgsql("Host=localhost").Options),
            _ => new Bank.Modulos.Transferencias.Infrastructure.Persistencia.TransferenciasDbContext(
                new DbContextOptionsBuilder<Bank.Modulos.Transferencias.Infrastructure.Persistencia.TransferenciasDbContext>().UseNpgsql("Host=localhost").Options),
        };

        var propriedades = contexto.Model.GetEntityTypes()
            .SelectMany(e => e.GetProperties())
            .Where(p => ImplementaIdentificador(Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType))
            .ToList();

        Assert.NotEmpty(propriedades);
        var violacoes = propriedades
            .Where(p => p.GetTypeMapping().Converter?.ProviderClrType != typeof(Guid))
            .Select(p => $"{p.DeclaringType.DisplayName()}.{p.Name}")
            .ToList();

        Assert.True(violacoes.Count == 0, $"Registre o IdentificadorConverter no contexto {nome} para: " + string.Join(", ", violacoes));
    }

    private static bool TerminaEmId(string nome) => nome.EndsWith("Id", StringComparison.OrdinalIgnoreCase);

    private static bool EhGuid(Type tipo) => (Nullable.GetUnderlyingType(tipo) ?? tipo) == typeof(Guid);

    private static bool ImplementaIdentificador(Type tipo) => tipo.GetInterfaces()
        .Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IIdentificador<>));
}
