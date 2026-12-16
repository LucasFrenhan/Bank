using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using static Bank.IntegrationTests.ApiCartoes;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>Notificações de <c>cobranca.paga</c> (specs/014-cartao-credito-cobrancas, US7; FR-021, FR-035).</summary>
public class NotificacoesCobrancaTests(AmbienteMensageria ambiente) : IClassFixture<AmbienteMensageria>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CobrancaPaga_GeraDuasNotificacoes_NoMesmoTrace_SemDadosDoCartao()
    {
        await ambiente.Worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartao = await EmitirCartaoAsync(client, await CriarPfAsync(client));
        var cobranca = await EmitirAsync(client, pj, 1299.90m);
        using (var pagamento = await PagarAsync(client, cartao, cobranca))
        {
            Assert.Equal(HttpStatusCode.OK, pagamento.StatusCode);
        }

        await using var contexto = ambiente.Api.CriarContexto();
        await using var notificacoesContexto = ambiente.Api.CriarContextoNotificacoes();
        var evento = contexto.EventosOutbox.AsEnumerable().Single(e => e.Tipo == "cobranca.paga" && e.Payload.Contains(cobranca.ToString(), StringComparison.Ordinal));
        Assert.True(await BankWorkerFactory.AguardarAsync(async () => await notificacoesContexto.NotificacoesAuditoria.CountAsync(n => n.EventoId == evento.Id, Ct) == 2), "As notificações não foram gravadas.");

        var notificacoes = await notificacoesContexto.NotificacoesAuditoria.AsNoTracking().Where(n => n.EventoId == evento.Id).ToListAsync(Ct);
        var comprovante = Assert.Single(notificacoes, n => n.Tipo == TipoNotificacao.ComprovanteCobranca);
        Assert.Equal((cartao.Conta.UsuarioId, "Você pagou R$ 1.299,90 para Empresa Exemplo Ltda no cartão de crédito."), (comprovante.UsuarioDestinoId.Valor, comprovante.Mensagem));
        var aviso = Assert.Single(notificacoes, n => n.Tipo == TipoNotificacao.CobrancaPaga);
        Assert.Equal((pj.UsuarioId, "A sua cobrança de R$ 1.299,90 foi paga."), (aviso.UsuarioDestinoId.Valor, aviso.Mensagem));
        Assert.All(notificacoes, n => Assert.DoesNotContain(cartao.UltimosDigitos, n.Mensagem, StringComparison.Ordinal));

        var id = evento.Id.Valor.ToString();
        Assert.True(await BankWorkerFactory.AguardarAsync(() => SpansMensageria.DoEvento(ambiente.Worker, "notificacoes.cobrancas.fila process", id) is not null));
        var consumo = SpansMensageria.DoEvento(ambiente.Worker, "notificacoes.cobrancas.fila process", id)!;
        Assert.Equal(evento.TraceParent!.Split('-')[1], consumo.TraceId.ToHexString());
        Assert.Contains(ambiente.Worker.Medicoes, m => m.Nome == "bank.notificacoes.enviadas" && m.Tags["papel"] == "lojista");
    }

    /// <summary>specs/028-notificacoes-clientes, US3 (FR-008, FR-014; T027).</summary>
    [Fact]
    public async Task CobrancaPaga_LojistaComPagamentoCobrancaAprovado_PagadorSemNotificacaoDeCliente()
    {
        await ambiente.Worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartao = await EmitirCartaoAsync(client, await CriarPfAsync(client));
        var cobranca = await EmitirAsync(client, pj, 89.90m);
        using (var pagamento = await PagarAsync(client, cartao, cobranca))
        {
            Assert.Equal(HttpStatusCode.OK, pagamento.StatusCode);
        }

        System.Text.Json.JsonElement itens = default;
        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
        {
            itens = (await GetOkAsync(client, pj.Token, ApiNotificacoes.Notificacoes)).GetProperty("itens");
            return itens.GetArrayLength() == 1;
        }, TimeSpan.FromMinutes(1)), "A notificação do lojista não apareceu.");
        var notificacao = itens[0];
        Assert.Equal(("PagamentoCobrancaAprovado", "A sua cobrança de R$ 89,90 foi paga."), (notificacao.GetProperty("tipo").GetString(), notificacao.GetProperty("mensagem").GetString()));
        Assert.Equal(("cobranca", cobranca), (notificacao.GetProperty("recurso").GetProperty("tipo").GetString(), notificacao.GetProperty("recurso").GetProperty("id").GetGuid()));
        Assert.Equal(0, (await GetOkAsync(client, cartao.Conta.Token, ApiNotificacoes.Contagem)).GetProperty("naoLidas").GetInt32());

        await using var contexto = ambiente.Api.CriarContexto();
        var evento = contexto.EventosOutbox.AsNoTracking().AsEnumerable().Single(e => e.Tipo == "cobranca.paga" && e.Payload.Contains(cobranca.ToString(), StringComparison.Ordinal));
        Assert.Equal(2, await ContarAsync(ambiente.Api, evento.Id.Valor));

        var (conexao, canal) = await ambiente.Worker.AbrirCanalAsync(Ct);
        await using (conexao)
        await using (canal)
        {
            await BankWorkerFactory.PublicarAsync(canal, evento.Payload, evento.Id.Valor.ToString(), tipo: "cobranca.paga", routingKey: "cobranca.paga", cancellationToken: Ct);
        }

        Assert.True(await BankWorkerFactory.AguardarAsync(() => ambiente.Worker.Medicoes.Any(m =>
            m.Nome == "banco.eventos.processados" && m.Tags["tipo_evento"] == "cobranca.paga" && m.Tags["status"] == "duplicado")));
        Assert.Equal(1, (await GetOkAsync(client, pj.Token, ApiNotificacoes.Notificacoes)).GetProperty("totalItens").GetInt32());
        Assert.Equal(2, await ContarAsync(ambiente.Api, evento.Id.Valor));
    }

    /// <summary>Aprovação da cobrança direcionada: o lojista é avisado como no pagamento por link (specs/028-notificacoes-clientes, T064).</summary>
    [Fact]
    public async Task CobrancaDirecionadaAprovada_LojistaComPagamentoCobrancaAprovado()
    {
        await ambiente.Worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartao = await EmitirCartaoAsync(client, await CriarPfAsync(client));
        var cobranca = (await PostOkAsync(client, pj.Token, Cobrancas,
            new { valor = 120m, descricao = "Pedido", destinatarioDocumento = cartao.Conta.Documento }, status: HttpStatusCode.Created)).GetProperty("cobrancaId").GetGuid();
        await PostOkAsync(client, cartao.Conta.Token, $"{Cobrancas}/{cobranca}/aprovar", chave: Guid.NewGuid());

        System.Text.Json.JsonElement itens = default;
        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
        {
            itens = (await GetOkAsync(client, pj.Token, ApiNotificacoes.Notificacoes)).GetProperty("itens");
            return itens.GetArrayLength() == 1;
        }, TimeSpan.FromMinutes(1)), "A notificação do lojista não apareceu.");
        Assert.Equal(("PagamentoCobrancaAprovado", "A sua cobrança de R$ 120,00 foi paga."), (itens[0].GetProperty("tipo").GetString(), itens[0].GetProperty("mensagem").GetString()));
    }

    /// <summary>Cancelamento da direcionada: só a destinatária é avisada, uma vez (specs/030-cobrancas-recebidas, US4; FR-028; T043).</summary>
    [Fact]
    public async Task DirecionadaCancelada_UmaNotificacaoADestinataria_NenhumaAPj()
    {
        await ambiente.Worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();
        var pj = await CriarPjAsync(client);
        var cartao = await EmitirCartaoAsync(client, await CriarPfAsync(client));
        var cobranca = await RecusaCobrancaTests.EmitirParaAsync(client, pj, cartao.Conta);

        await PostOkAsync(client, pj.Token, $"{Cobrancas}/{cobranca}/cancelar");
        using (var repetido = await PostAsync(client, pj.Token, $"{Cobrancas}/{cobranca}/cancelar"))
        {
            Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        }

        var notificacao = await AvisoDeRecusaTests.AguardarUnicaAsync(client, cartao.Conta, "CobrancaCancelada");
        Assert.Equal("Empresa Exemplo Ltda cancelou a cobrança de R$ 250,00.", notificacao.GetProperty("mensagem").GetString());
        Assert.Equal(cobranca, notificacao.GetProperty("recurso").GetProperty("id").GetGuid());

        await AvisoDeRecusaTests.ReentregarAsync(ambiente, "cobranca.cancelada", cobranca); // confere também que há um evento só
        await AvisoDeRecusaTests.AguardarUnicaAsync(client, cartao.Conta, "CobrancaCancelada");
        Assert.Equal(0, (await GetOkAsync(client, pj.Token, ApiNotificacoes.Notificacoes)).GetProperty("totalItens").GetInt32());
    }

    [Fact]
    public async Task PorLinkCancelada_PublicaOEvento_SemNotificar()
    {
        await ambiente.Worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();
        var pj = await CriarPjAsync(client);
        var cobranca = await EmitirAsync(client, pj, 60m);

        await PostOkAsync(client, pj.Token, $"{Cobrancas}/{cobranca}/cancelar");

        await using var contexto = ambiente.Api.CriarContexto();
        var evento = contexto.EventosOutbox.AsNoTracking().AsEnumerable().Single(e => e.Tipo == "cobranca.cancelada" && e.Payload.Contains(cobranca.ToString(), StringComparison.Ordinal));
        Assert.DoesNotContain("destinatarioUsuarioId", evento.Payload, StringComparison.Ordinal);
        var id = evento.Id.Valor.ToString();
        Assert.True(await BankWorkerFactory.AguardarAsync(() => SpansMensageria.DoEvento(ambiente.Worker, "notificacoes.cobrancas-canceladas.fila process", id) is not null), "O evento não foi consumido.");
        await using var notificacoes = ambiente.Api.CriarContextoNotificacoes();
        Assert.False(await notificacoes.NotificacoesCliente.AnyAsync(n => n.EventoId == evento.Id, Ct));
    }

    [Fact]
    public async Task EventoReentregue_NadaNovo()
    {
        await ambiente.Worker.IniciarProntoAsync();
        var (pagador, lojista) = await UsuariosDeTeste.CriarParAsync(ambiente.Api);
        var eventoId = Guid.CreateVersion7();

        await PublicarAsync(ambiente.Worker, eventoId, pagador, lojista);
        Assert.True(await BankWorkerFactory.AguardarAsync(async () => await ContarAsync(ambiente.Api, eventoId) == 2));
        await PublicarAsync(ambiente.Worker, eventoId, pagador, lojista);

        Assert.True(await BankWorkerFactory.AguardarAsync(() => ambiente.Worker.Medicoes.Any(m =>
            m.Nome == "banco.eventos.processados" && m.Tags["tipo_evento"] == "cobranca.paga" && m.Tags["status"] == "duplicado")));
        Assert.Equal(2, await ContarAsync(ambiente.Api, eventoId));
    }

    [Fact]
    public async Task MensagemInvalida_VaiDiretoParaADlq()
    {
        await ambiente.Worker.IniciarProntoAsync();
        var eventoId = Guid.CreateVersion7();

        await PublicarCorpoAsync(ambiente.Worker, eventoId, $$"""{ "eventoId": "{{eventoId}}", "versao": 1 }""");

        Assert.Equal("mensagem-invalida", await AguardarMotivoNaDlqAsync(ambiente.Worker, eventoId));
        Assert.Equal(0, await ContarAsync(ambiente.Api, eventoId));
    }

    internal static async Task<int> ContarAsync(BankApiFactory api, Guid eventoId)
    {
        await using var contexto = api.CriarContextoNotificacoes();
        return await contexto.NotificacoesAuditoria.CountAsync(n => n.EventoId == EventoId.De(eventoId), Ct);
    }

    internal static Task PublicarAsync(BankWorkerFactory worker, Guid eventoId, Guid pagador, Guid lojista) =>
        PublicarCorpoAsync(worker, eventoId, string.Create(CultureInfo.InvariantCulture, $$"""
            { "eventoId": "{{eventoId}}", "tipoEvento": "CobrancaPaga", "versao": 1, "cobrancaId": "{{Guid.CreateVersion7()}}", "lojistaUsuarioId": "{{lojista}}",
              "pagadorUsuarioId": "{{pagador}}", "valor": 10.00, "ultimosDigitosCartao": "7899", "ocorridoEm": "2026-11-24T12:00:00+00:00", "lojistaNome": "Loja" }
            """));

    internal static async Task<string?> AguardarMotivoNaDlqAsync(BankWorkerFactory worker, Guid eventoId)
    {
        var (conexao, canal) = await worker.AbrirCanalAsync(Ct);
        await using (conexao)
        await using (canal)
        {
            string? motivo = null;
            Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
            {
                var mensagem = await canal.BasicGetAsync("notificacoes.cobrancas.dlq", autoAck: true, Ct);
                if (mensagem?.BasicProperties.MessageId != eventoId.ToString())
                {
                    return false;
                }

                motivo = Encoding.UTF8.GetString((byte[])mensagem.BasicProperties.Headers!["x-motivo"]!);
                return true;
            }), "A mensagem não chegou à DLQ.");
            return motivo;
        }
    }

    private static async Task PublicarCorpoAsync(BankWorkerFactory worker, Guid eventoId, string corpo)
    {
        var (conexao, canal) = await worker.AbrirCanalAsync(Ct);
        await using (conexao)
        await using (canal)
        {
            await BankWorkerFactory.PublicarAsync(canal, corpo, eventoId.ToString(), tipo: "cobranca.paga", routingKey: "cobranca.paga", cancellationToken: Ct);
        }
    }
}

/// <summary>Notificador de cobrança que falha nas N primeiras chamadas (ou sempre).</summary>
internal sealed class NotificadorCobrancaControlavel : INotificadorCobranca
{
    public int FalhasRestantes { get; set; }

    public int Chamadas { get; private set; }

    public Task NotificarAsync(NotificacaoCobranca notificacao, CancellationToken cancellationToken)
    {
        Chamadas++;
        if (FalhasRestantes > 0)
        {
            FalhasRestantes--;
            throw new InvalidOperationException("Serviço de notificação indisponível (dublê).");
        }

        return Task.CompletedTask;
    }
}

public sealed class AmbienteNotificadorCobranca : AmbienteMensageria
{
    internal NotificadorCobrancaControlavel Notificador { get; } = new();

    protected override void ConfigurarServicosDoWorker(IServiceCollection services) =>
        services.AddSingleton<INotificadorCobranca>(Notificador);
}

/// <summary>Novas tentativas pelas filas de espera e DLQ de cobranças (specs/014-cartao-credito-cobrancas, US7, cenário 3).</summary>
public class NovaTentativaCobrancaTests(AmbienteNotificadorCobranca ambiente) : IClassFixture<AmbienteNotificadorCobranca>
{
    [Theory]
    [InlineData(2, 3, false)]
    [InlineData(int.MaxValue, 4, true)]
    public async Task Falha_PassaPelaEspera_EEsgotadaVaiParaADlq(int falhas, int execucoes, bool dlq)
    {
        await ambiente.Worker.IniciarProntoAsync();
        var antes = ambiente.Notificador.Chamadas;
        ambiente.Notificador.FalhasRestantes = falhas;
        var eventoId = Guid.CreateVersion7();

        await NotificacoesCobrancaTests.PublicarAsync(ambiente.Worker, eventoId, Guid.CreateVersion7(), Guid.CreateVersion7());

        if (dlq)
        {
            Assert.Equal("tentativas-esgotadas", await NotificacoesCobrancaTests.AguardarMotivoNaDlqAsync(ambiente.Worker, eventoId));
        }

        Assert.True(await BankWorkerFactory.AguardarAsync(() => ambiente.Notificador.Chamadas - antes == execucoes));
        ambiente.Notificador.FalhasRestantes = 0;
    }
}
