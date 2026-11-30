using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Compatibilidade do outbox com a extração de Transferências (specs/020-modulo-transferencias, US3): um evento pendente
/// gravado pela versão anterior é publicado e consumido pela nova. Ambiente de mensageria próprio, para não somar
/// medições com <see cref="PublicacaoOutboxTests"/>.
/// </summary>
public class EventoPendenteOutboxTests(AmbienteMensageria ambiente) : IClassFixture<AmbienteMensageria>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Evento gravado no outbox antes da extração de Transferências e ainda pendente no deploy é publicado e consumido
    /// normalmente (specs/020-modulo-transferencias, US3, caso-limite; FR-010): o payload é o formato da <c>main</c>,
    /// escrito à mão, sem passar pelo código novo.
    /// </summary>
    [Fact]
    public async Task EventoPendenteGravadoAntesDaExtracao_EPublicadoENotificado()
    {
        ambiente.Worker.Iniciar();
        using var client = ambiente.Api.CreateClient();
        var pf = await CriarPfAsync(client);
        var pj = await CriarPjAsync(client);
        var eventoId = Guid.CreateVersion7();
        var ocorridoEm = new DateTimeOffset(2026, 11, 28, 18, 30, 0, TimeSpan.Zero);
        var payload =
            $$"""{"eventoId":"{{eventoId}}","tipoEvento":"TransferenciaConcluida","versao":1,"transferenciaId":"{{Guid.CreateVersion7()}}","pagadorUsuarioId":"{{pf.UsuarioId}}","pagadorNome":"Pagador Antigo","recebedorUsuarioId":"{{pj.UsuarioId}}","recebedorNome":"Recebedor Antigo","valor":4.20,"descricao":null,"ocorridoEm":"2026-11-28T18:30:00+00:00"}""";

        await using (var conexao = new NpgsqlConnection(ambiente.Api.ConnectionString))
        {
            await conexao.OpenAsync(Ct);
            await using var comando = new NpgsqlCommand(
                "INSERT INTO mensageria.outbox_eventos (id, tipo, versao, payload, ocorrido_em) VALUES (@id, 'transferencia.concluida', 1, @payload::jsonb, @ocorridoEm)",
                conexao);
            comando.Parameters.AddWithValue("id", eventoId);
            comando.Parameters.AddWithValue("payload", payload);
            comando.Parameters.AddWithValue("ocorridoEm", ocorridoEm);
            await comando.ExecuteNonQueryAsync(Ct);
        }

        Assert.True(await BankWorkerFactory.AguardarAsync(() => ProcessadoAsync(eventoId), TimeSpan.FromSeconds(10)),
            "O evento pendente não foi processado.");

        await using var contexto = ambiente.Api.CriarContexto();
        await using var notificacoesContexto = ambiente.Api.CriarContextoNotificacoes();
        var evento = EventoId.De(eventoId);
        Assert.NotNull(await contexto.EventosOutbox.Where(e => e.Id == evento).Select(e => e.PublicadoEm).SingleAsync(Ct));
        var notificacoes = await notificacoesContexto.NotificacoesAuditoria.Where(n => n.EventoId == evento).ToListAsync(Ct);
        Assert.Equal(2, notificacoes.Count);
        Assert.Equal(UsuarioId.De(pf.UsuarioId), Assert.Single(notificacoes, n => n.Tipo == TipoNotificacao.ComprovanteEnvio).UsuarioDestinoId);
        Assert.Equal(UsuarioId.De(pj.UsuarioId), Assert.Single(notificacoes, n => n.Tipo == TipoNotificacao.AvisoCredito).UsuarioDestinoId);
    }

    private async Task<bool> ProcessadoAsync(Guid eventoId)
    {
        await using var contexto = ambiente.Api.CriarContexto();
        return await contexto.EventosProcessados.AnyAsync(e => e.EventoId == EventoId.De(eventoId), Ct);
    }
}
