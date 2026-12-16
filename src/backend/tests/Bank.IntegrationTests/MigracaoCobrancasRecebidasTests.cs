using Bank.Modulos.Cobrancas.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using static Bank.IntegrationTests.Migracao.MigracoesDeTeste;

namespace Bank.IntegrationTests;

/// <summary>
/// Migration <c>CobrancasRecebidas</c> sobre um banco com cobranças (specs/030-cobrancas-recebidas, FR-005; R9; T007): só a
/// direcionada pendente recebe prazo, de 7 dias contados da implantação. O <c>Down</c> devolve a estrutura anterior.
/// </summary>
public class MigracaoCobrancasRecebidasTests
{
    private const string Anterior = "CobrancaDirecionada";
    private const string Nova = "CobrancasRecebidas";

    private const string Linhas =
        "SELECT descricao || '|' || status || '|' || coalesce(valida_ate::text, '-') FROM cobrancas.cobrancas ORDER BY descricao";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task MigrarCobrancasAsync(string cs, string migracao)
    {
        await using var contexto = new CobrancasDbContext(new DbContextOptionsBuilder<CobrancasDbContext>()
            .UseNpgsql(cs, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", CobrancasDbContext.Schema)).Options);
        await contexto.GetService<IMigrator>().MigrateAsync(migracao, Ct);
    }

    private static string Inserir(string descricao, string codigo, string status, bool direcionada) =>
        $"""
        INSERT INTO cobrancas.cobrancas (id, codigo, lojista_usuario_id, carteira_destino_id, valor, descricao, status, criado_em, cancelada_em, destinatario_usuario_id)
        VALUES (gen_random_uuid(), '{codigo}', gen_random_uuid(), gen_random_uuid(), 10, '{descricao}', '{status}', now() - interval '60 days',
                {(status == "Cancelada" ? "now()" : "NULL")}, {(direcionada ? "gen_random_uuid()" : "NULL")});
        """;

    [Fact]
    public async Task DirecionadaPendente_RecebeSeteDias_AsOutrasFicamSemPrazo_EDownRestaura()
    {
        var cs = await PostgresCompartilhado.CriarConnectionStringAsync();
        await MigrarCobrancasAsync(cs, Anterior);
        await ExecutarAsync(cs,
            Inserir("a-pendente", "22222222", "Pendente", true)
            + Inserir("b-cancelada", "33333333", "Cancelada", true)
            + Inserir("c-link", "44444444", "Pendente", false), Ct);
        var dia = await EscalarAsync<string>(cs, "SELECT ((now() AT TIME ZONE 'America/Sao_Paulo')::date + 7)::text", Ct);

        await MigrarCobrancasAsync(cs, Nova);

        Assert.Equal([$"a-pendente|Pendente|{dia}", "b-cancelada|Cancelada|-", "c-link|Pendente|-"], await ListarAsync(cs, Linhas, Ct));
        Assert.Equal(
            ["CREATE INDEX ix_cobrancas_a_expirar ON cobrancas.cobrancas USING btree (valida_ate) WHERE (((status)::text = 'Pendente'::text) AND (valida_ate IS NOT NULL))"],
            await ListarAsync(cs, "SELECT indexdef FROM pg_indexes WHERE schemaname = 'cobrancas' AND indexname = 'ix_cobrancas_a_expirar'", Ct));

        await ExecutarAsync(cs, "UPDATE cobrancas.cobrancas SET status = 'Recusada', recusada_em = '2026-12-16 12:00+00' WHERE descricao = 'a-pendente'", Ct);
        await MigrarCobrancasAsync(cs, Anterior);

        Assert.Equal(
            ["a-pendente|Cancelada|t", "b-cancelada|Cancelada|f", "c-link|Pendente|"],
            await ListarAsync(cs, "SELECT concat(descricao, '|', status, '|', cancelada_em = '2026-12-16 12:00+00') FROM cobrancas.cobrancas ORDER BY descricao", Ct));
    }
}
