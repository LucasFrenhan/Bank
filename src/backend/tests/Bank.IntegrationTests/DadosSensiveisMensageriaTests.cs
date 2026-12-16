using System.Net;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiTransferencias;

namespace Bank.IntegrationTests;

/// <summary>
/// Nomes, descrição, documentos, e-mails, payload e credenciais do broker nunca aparecem em logs,
/// spans ou métricas da mensageria, e as tags de métrica não têm identificadores
/// (specs/010-mensageria-rabbitmq, FR-023; constituição, Princípio VI). O texto das notificações
/// persistidas, que leva os nomes, também fica fora da telemetria (specs/011-notificacoes-auditoria, FR-010).
/// </summary>
public class DadosSensiveisMensageriaTests(AmbienteMensageria ambiente) : IClassFixture<AmbienteMensageria>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // "tipo": tipo da notificação ao cliente (specs/028-notificacoes-clientes, R12), um valor fixo, sem dado pessoal.
    private static readonly HashSet<string> TagsPermitidas = new(StringComparer.Ordinal) { "tipo_evento", "status", "motivo", "papel", "tipo" };

    private static readonly string[] TiposDeEncerramento = ["cobranca.recusada", "cobranca.cancelada", "cobranca.expirada"];

    [Fact]
    public async Task PublicacaoConsumoEDlq_NaoExpoemDadosSensiveis()
    {
        var worker = ambiente.Worker;
        await worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();

        const string nomePagador = "Pagadora Confidencial";
        const string nomeRecebedor = "Recebedora Sigilosa Ltda";
        const string descricao = "Presente secreto";
        var emailPagador = Dados.Email();
        var cpf = Dados.Cpf();
        var emailRecebedor = Dados.Email();
        var cnpj = Dados.CnpjAlfanumerico();
        var cadastro = await ApiBank.RegistrarAsync(client, new { nomeCompleto = nomePagador, email = emailPagador, documento = cpf, tipoConta = "PessoaFisica", senha = Dados.SenhaValida });
        await ApiBank.RegistrarAsync(client, new { nomeCompleto = nomeRecebedor, email = emailRecebedor, documento = cnpj, tipoConta = "PessoaJuridica", senha = Dados.SenhaValida });
        var pagador = new ContaTeste(emailPagador, cpf, cadastro.GetProperty("usuarioId").GetGuid(), cadastro.GetProperty("carteiraId").GetGuid(),
            await ApiBank.ObterTokenAsync(client, emailPagador));

        using (var resposta = await TransferirAsync(client, pagador, cnpj, 1.00m, descricao: descricao))
        {
            Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        }

        Assert.True(await BankWorkerFactory.AguardarAsync(() =>
            worker.TextosDosLogs().Count(t => t.Contains("Notificação de transferência", StringComparison.Ordinal)
                && t.Contains($"UsuarioId={pagador.UsuarioId}", StringComparison.Ordinal)) == 1));

        // Mensagem inválida carregando os mesmos dados: vai para a DLQ sem vazar nada no diagnóstico.
        var invalidaId = Guid.CreateVersion7();
        var (conexao, canal) = await worker.AbrirCanalAsync(Ct);
        await using (conexao)
        await using (canal)
        {
            await BankWorkerFactory.PublicarAsync(canal, $$"""{"eventoId":"{{invalidaId}}","pagadorNome":"{{nomePagador}}","descricao":"{{descricao}}"}""",
                invalidaId.ToString(), cancellationToken: Ct);
        }

        Assert.True(await BankWorkerFactory.AguardarAsync(async () => await NovaTentativaEDlqTests.LerDaDlqAsync(worker, invalidaId) is { } naDlq
            && !Contem(NovaTentativaEDlqTests.Texto(naDlq, "x-ultimo-erro") ?? string.Empty, nomePagador, descricao)));

        string[] sensiveis = [nomePagador, nomeRecebedor, descricao, cpf, Dados.CpfComMascara(cpf), cnpj, emailPagador, emailRecebedor, RabbitMqCompartilhado.Senha];
        var textos = worker.TextosDosLogs()
            .Concat(worker.Spans.Copiar().SelectMany(s => s.TagObjects.Select(t => $"{s.DisplayName} {t.Key}={t.Value}")))
            .Concat(worker.Medicoes.SelectMany(m => m.Tags.Select(t => $"{m.Nome} {t.Key}={t.Value}")))
            .ToList();
        Assert.NotEmpty(textos);

        // Spec 011 (FR-010): os nomes entram só no texto persistido, nunca na telemetria.
        // O log da notificação sai antes do commit do consumidor: aguarda a linha ficar visível.
        List<string> mensagens = [];
        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
        {
            await using var contexto = ambiente.Api.CriarContextoNotificacoes();
            mensagens = await contexto.NotificacoesAuditoria
                .Where(n => n.UsuarioDestinoId == UsuarioId.De(pagador.UsuarioId))
                .Select(n => n.Mensagem)
                .ToListAsync(Ct);
            return mensagens.Count == 1;
        }));

        Assert.Equal($"Você enviou R$ 1,00 para {nomeRecebedor}.", mensagens[0]);
        Assert.DoesNotContain(textos, t => t.Contains("Você enviou", StringComparison.Ordinal) || t.Contains("Você recebeu", StringComparison.Ordinal));
        foreach (var sensivel in sensiveis)
        {
            Assert.DoesNotContain(textos, t => t.Contains(sensivel, StringComparison.OrdinalIgnoreCase));
        }

        Assert.All(worker.Medicoes.Where(m => m.Nome.StartsWith("banco.", StringComparison.Ordinal) || m.Nome.StartsWith("bank.notificacoes", StringComparison.Ordinal)),
            m => Assert.Subset(TagsPermitidas, m.Tags.Keys.ToHashSet(StringComparer.Ordinal)));
    }

    /// <summary>
    /// Eventos novos consumidos por Notificações (specs/028-notificacoes-clientes, T072): o payload de
    /// <c>cobranca.emitida</c> não tem documento nem descrição, e a telemetria do Worker não tem nomes, documento, número
    /// de cartão nem o texto das notificações ao cliente.
    /// </summary>
    [Fact]
    public async Task CobrancaDirecionadaEAprovacao_NaoExpoemDadosSensiveis()
    {
        var worker = ambiente.Worker;
        await worker.IniciarProntoAsync();
        using var client = ambiente.Api.CreateClient();

        const string nomePf = "Destinataria Confidencial";
        const string nomePj = "Lojista Confidencial Ltda";
        const string descricao = "Encomenda sigilosa";
        var emailPf = Dados.Email();
        var cpf = Dados.Cpf();
        var emailPj = Dados.Email();
        var cnpj = Dados.CnpjAlfanumerico();
        await ApiBank.RegistrarAsync(client, new { nomeCompleto = nomePf, email = emailPf, documento = cpf, tipoConta = "PessoaFisica", senha = Dados.SenhaValida });
        await ApiBank.RegistrarAsync(client, new { nomeCompleto = nomePj, email = emailPj, documento = cnpj, tipoConta = "PessoaJuridica", senha = Dados.SenhaValida });
        var pf = new ContaTeste(emailPf, cpf, Guid.Empty, Guid.Empty, await ApiBank.ObterTokenAsync(client, emailPf));
        var pj = new ContaTeste(emailPj, cnpj, Guid.Empty, Guid.Empty, await ApiBank.ObterTokenAsync(client, emailPj));
        var cartao = await ApiCartoes.EmitirCartaoAsync(client, pf);

        var cobranca = (await ApiCartoes.PostOkAsync(client, pj.Token, ApiCartoes.Cobrancas,
            new { valor = 75m, descricao, destinatarioDocumento = cpf }, status: HttpStatusCode.Created)).GetProperty("cobrancaId").GetGuid();
        await ApiCartoes.PostOkAsync(client, pf.Token, $"{ApiCartoes.Cobrancas}/{cobranca}/aprovar", chave: Guid.NewGuid());

        // Os três encerramentos sem pagamento (specs/030-cobrancas-recebidas, T057): recusada, cancelada e expirada.
        var encerradas = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            encerradas.Add((await ApiCartoes.PostOkAsync(client, pj.Token, ApiCartoes.Cobrancas,
                new { valor = 20m + i, descricao, destinatarioDocumento = cpf }, status: HttpStatusCode.Created)).GetProperty("cobrancaId").GetGuid());
        }

        await ApiCartoes.PostOkAsync(client, pf.Token, $"{ApiCartoes.Cobrancas}/{encerradas[0]}/recusar");
        await ApiCartoes.PostOkAsync(client, pj.Token, $"{ApiCartoes.Cobrancas}/{encerradas[1]}/cancelar");
        await using (var contexto = ambiente.Api.CriarContextoCobrancas())
        {
            var vencida = Bank.Modulos.Cobrancas.Contratos.CobrancaId.De(encerradas[2]);
            await contexto.Cobrancas.Where(c => c.Id == vencida).ExecuteUpdateAsync(c => c.SetProperty(x => x.ValidaAte, new DateOnly(2026, 1, 2)), Ct);
        }

        await using (var escopo = worker.Services.CreateAsyncScope())
        {
            var rodada = await escopo.ServiceProvider.GetRequiredService<Bank.Modulos.Cobrancas.Application.Processamento.ExpirarCobrancas>().ExecutarAsync(Ct);
            Assert.Equal((1, 0), (rodada.Expiradas, rodada.Falhas));
        }

        // Destinatária: quatro emissões e o cancelamento. Lojista: o pagamento, a recusa e a expiração.
        Assert.True(await BankWorkerFactory.AguardarAsync(async () =>
            (await ApiCartoes.GetOkAsync(client, pf.Token, ApiNotificacoes.Notificacoes)).GetProperty("totalItens").GetInt32() == 5
            && (await ApiCartoes.GetOkAsync(client, pj.Token, ApiNotificacoes.Notificacoes)).GetProperty("totalItens").GetInt32() == 3, TimeSpan.FromMinutes(1)));

        await using (var contexto = ambiente.Api.CriarContexto())
        {
            var eventos = contexto.EventosOutbox.AsNoTracking().AsEnumerable().ToList();
            var emitida = eventos.Single(e => e.Tipo == "cobranca.emitida" && e.Payload.Contains(cobranca.ToString(), StringComparison.Ordinal));
            Assert.False(Contem(emitida.Payload, cpf, descricao, nomePf, cartao.Numero));
            foreach (var (tipo, id) in TiposDeEncerramento.Zip(encerradas))
            {
                var encerramento = eventos.Single(e => e.Tipo == tipo && e.Payload.Contains(id.ToString(), StringComparison.Ordinal));
                Assert.False(Contem(encerramento.Payload, cpf, cnpj, descricao, emailPf, emailPj, cartao.Numero));
            }
        }

        // Sem o CVV: com 3 dígitos, ele aparece por acaso em qualquer texto (durações, ids); o número cobre o cartão.
        string[] sensiveis = [nomePf, nomePj, descricao, cpf, Dados.CpfComMascara(cpf), cnpj, emailPf, emailPj, cartao.Numero];
        var textos = worker.TextosDosLogs()
            .Concat(worker.Spans.Copiar().SelectMany(s => s.TagObjects.Select(t => $"{s.DisplayName} {t.Key}={t.Value}")))
            .Concat(worker.Medicoes.SelectMany(m => m.Tags.Select(t => $"{m.Nome} {t.Key}={t.Value}")))
            .ToList();
        Assert.NotEmpty(textos);
        Assert.DoesNotContain(textos, t => Contem(t, "enviou uma cobrança", "foi paga", "recusou a sua cobrança", "expirou sem resposta", "cancelou a cobrança"));
        foreach (var sensivel in sensiveis)
        {
            Assert.DoesNotContain(textos, t => t.Contains(sensivel, StringComparison.OrdinalIgnoreCase));
        }

        Assert.All(worker.Medicoes.Where(m => m.Nome.StartsWith("banco.", StringComparison.Ordinal) || m.Nome.StartsWith("bank.notificacoes", StringComparison.Ordinal)),
            m => Assert.Subset(TagsPermitidas, m.Tags.Keys.ToHashSet(StringComparer.Ordinal)));
    }

    private static bool Contem(string texto, params string[] valores) => valores.Any(v => texto.Contains(v, StringComparison.OrdinalIgnoreCase));
}
