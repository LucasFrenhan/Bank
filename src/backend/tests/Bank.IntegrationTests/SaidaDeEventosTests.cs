using System.Diagnostics;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.IntegrationTests;

/// <summary>
/// Saída de eventos do Shared Kernel sobre o outbox do schema mensageria (specs/020-modulo-transferencias, FR-011; research
/// R4): o evento só existe depois da confirmação da unidade de trabalho, some com ela desfeita e guarda o
/// <c>traceparent</c> ativo na gravação.
/// </summary>
public class SaidaDeEventosTests(BankApiFactory factory) : IClassFixture<BankApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Confirmada_GravaNoOutbox()
    {
        var evento = Evento();

        await using (var escopo = factory.CriarEscopo())
        {
            var (unidade, saida) = Servicos(escopo);
            await unidade.IniciarAsync(Ct);
            saida.Adicionar(evento);

            Assert.False(await ExisteAsync(evento.Id)); // outra conexão não vê antes do commit
            Assert.True((await unidade.ConfirmarAsync(Ct)).Sucesso);
        }

        await using var contexto = factory.CriarContexto();
        var gravado = await contexto.EventosOutbox.AsNoTracking().SingleAsync(e => e.Id == evento.Id, Ct);
        Assert.Equal((evento.Tipo, evento.Versao, evento.OcorridoEm), (gravado.Tipo, gravado.Versao, gravado.OcorridoEm));
        Assert.Equal("{\"campo\": 1}", gravado.Payload);
        Assert.Null(gravado.PublicadoEm);
    }

    [Fact]
    public async Task Desfeita_NaoDeixaEvento()
    {
        var evento = Evento();

        await using (var escopo = factory.CriarEscopo())
        {
            var (unidade, saida) = Servicos(escopo);
            await unidade.IniciarAsync(Ct);
            saida.Adicionar(evento);
            await unidade.DesfazerAsync(Ct);
        }

        Assert.False(await ExisteAsync(evento.Id));
    }

    [Fact]
    public async Task ComAtividadeW3C_GuardaTraceparent()
    {
        var evento = Evento();
        string? traceParent;

        await using (var escopo = factory.CriarEscopo())
        {
            var (unidade, saida) = Servicos(escopo);
            await unidade.IniciarAsync(Ct);
            using (var atividade = new Activity("teste").SetIdFormat(ActivityIdFormat.W3C).Start())
            {
                traceParent = atividade.Id;
                saida.Adicionar(evento);
            }

            Assert.True((await unidade.ConfirmarAsync(Ct)).Sucesso);
        }

        await using var contexto = factory.CriarContexto();
        Assert.Equal(traceParent, await contexto.EventosOutbox.Where(e => e.Id == evento.Id).Select(e => e.TraceParent).SingleAsync(Ct));
    }

    private static EventoDeIntegracao Evento() =>
        new(EventoId.De(Guid.CreateVersion7()), "teste.saida", 1, "{\"campo\": 1}", new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));

    private static (IUnidadeDeTrabalho Unidade, ISaidaDeEventos Saida) Servicos(AsyncServiceScope escopo) =>
        (escopo.ServiceProvider.GetRequiredService<IUnidadeDeTrabalho>(), escopo.ServiceProvider.GetRequiredService<ISaidaDeEventos>());

    private async Task<bool> ExisteAsync(EventoId id)
    {
        await using var contexto = factory.CriarContexto();
        return await contexto.EventosOutbox.AnyAsync(e => e.Id == id, Ct);
    }
}
