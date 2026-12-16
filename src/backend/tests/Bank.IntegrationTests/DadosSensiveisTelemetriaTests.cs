using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace Bank.IntegrationTests;

/// <summary>
/// Fábrica que captura em memória logs e spans exportados pela API e, com um
/// <see cref="MeterListener"/>, cada medição dos meters da API no momento em que é registrada.
/// </summary>
/// <remarks>
/// As métricas não são lidas pelo exportador em memória do SDK: o que ele entrega depende de
/// quando o leitor coleta, e no CI a métrica de login recusado chegou a faltar (PR #35).
/// </remarks>
public sealed class TelemetriaCompletaApiFactory : BankApiFactory
{
    private readonly Lock _trava = new();
    private MeterListener? _ouvinte;

    public SynchronizedCollection<Activity> Spans { get; } = new();

    public SynchronizedCollection<LogRecord> Logs { get; } = new();

    /// <summary>Medições (instrumento, valor, tags) dos meters desta API.</summary>
    public ConcurrentQueue<(string Nome, double Valor, Dictionary<string, string?> Tags)> Medicoes { get; } = new();

    /// <summary>
    /// Passa a ouvir os meters criados pelo <see cref="IMeterFactory"/> desta API; o escopo do
    /// meter separa esta fábrica das outras que rodam em paralelo no mesmo processo.
    /// </summary>
    public void IniciarCapturaDeMetricas()
    {
        lock (_trava)
        {
            if (_ouvinte is not null)
            {
                return;
            }

            var fabricaDeMeters = Services.GetRequiredService<IMeterFactory>();
            _ouvinte = new MeterListener
            {
                InstrumentPublished = (instrumento, ouvinte) =>
                {
                    if (ReferenceEquals(instrumento.Meter.Scope, fabricaDeMeters))
                    {
                        ouvinte.EnableMeasurementEvents(instrumento);
                    }
                },
            };
            _ouvinte.SetMeasurementEventCallback<long>((i, v, tags, _) => Registrar(i.Name, v, tags));
            _ouvinte.SetMeasurementEventCallback<double>((i, v, tags, _) => Registrar(i.Name, v, tags));
            _ouvinte.Start();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        _ouvinte?.Dispose();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(Spans));
            services.ConfigureOpenTelemetryLoggerProvider(logging => logging.AddInMemoryExporter(Logs));
            // Decisão dos estornos, que no Worker roda no serviço hospedado (specs/027-pagamento-parcial-estorno, T105).
            services.AddScoped<Bank.Modulos.Cartoes.Application.Estornos.ReceberAvisoEstorno>();
        });
    }

    private void Registrar(string nome, double valor, ReadOnlySpan<KeyValuePair<string, object?>> tags) =>
        Medicoes.Enqueue((nome, valor, tags.ToArray().ToDictionary(t => t.Key, t => t.Value?.ToString())));
}

/// <summary>
/// SC-006 / FR-025: senha, token, documento, e-mail e número da conta (spec 012, FR-013) nunca
/// aparecem em logs ou traces; FR-027:
/// métricas de negócio publicadas com as tags corretas (research R9).
/// </summary>
public class DadosSensiveisTelemetriaTests(TelemetriaCompletaApiFactory factory) : IClassFixture<TelemetriaCompletaApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CadastroLoginEConsulta_NaoExpoemDadosSensiveisETemMetricas()
    {
        using var client = factory.CreateClient();
        factory.IniciarCapturaDeMetricas();
        const string senha = "Sigilosa#2026xyz";
        var email = Dados.Email();
        var cnpj = Dados.CnpjAlfanumerico();
        var cadastro = new { nomeCompleto = "Empresa Sigilosa", email, documento = Dados.CnpjComMascara(cnpj), tipoConta = "PessoaJuridica", senha };

        (await client.PostAsJsonAsync(ApiBank.Registrar, cadastro, Ct)).Dispose();
        (await client.PostAsJsonAsync(ApiBank.Login, new { email, senha = "Errada#2026xyz" }, Ct)).Dispose();
        string numeroConta;
        var token = await ApiBank.ObterTokenAsync(client, email, senha);
        using (var requisicao = new HttpRequestMessage(HttpMethod.Get, ApiBank.MinhaCarteira))
        {
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resposta = await client.SendAsync(requisicao, Ct);
            numeroConta = (await ApiBank.LerJsonAsync(resposta)).GetProperty("contaBancaria").GetProperty("numero").GetString()!;
        }

        // specs/005-usuarios-me: a consulta dos dados do titular também não deixa rastro sensível.
        using (var requisicao = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/usuarios/me", UriKind.Relative)))
        {
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resposta = await client.SendAsync(requisicao, Ct);
            Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        }

        ForcarExportacao();

        var textos = TextosExportados();
        Assert.NotEmpty(textos);
        // specs/012-dados-bancarios-carteira (FR-013): o número da conta também não aparece.
        string[] sensiveis = [senha, "Errada#2026xyz", token, token.Split('.')[1], cnpj, Dados.CnpjComMascara(cnpj), email, numeroConta];
        foreach (var sensivel in sensiveis)
        {
            Assert.DoesNotContain(textos, t => t.Contains(sensivel, StringComparison.OrdinalIgnoreCase));
        }

        AssertMetrica("bank.usuarios.cadastros", "tipo_conta", "PessoaJuridica");
        AssertMetrica("bank.autenticacao.logins", "resultado", "sucesso");
        AssertMetrica("bank.autenticacao.logins", "resultado", "falha");
    }

    /// <summary>Spec 006 (FR-009b, FR-020): transferência, consulta de destinatário e extrato.</summary>
    [Fact]
    public async Task Transferencias_NaoExpoemDadosSensiveisETemMetricas()
    {
        using var client = factory.CreateClient();
        factory.IniciarCapturaDeMetricas();
        var emailPagador = Dados.Email();
        var cpfPagador = Dados.Cpf();
        (await client.PostAsJsonAsync(ApiBank.Registrar, new { nomeCompleto = "Pagadora Reservada", email = emailPagador, documento = cpfPagador, tipoConta = "PessoaFisica", senha = Dados.SenhaValida }, Ct)).Dispose();
        var emailRecebedor = Dados.Email();
        var cnpjRecebedor = Dados.CnpjAlfanumerico();
        (await client.PostAsJsonAsync(ApiBank.Registrar, new { nomeCompleto = "Recebedora Reservada Ltda", email = emailRecebedor, documento = cnpjRecebedor, tipoConta = "PessoaJuridica", senha = Dados.SenhaValida }, Ct)).Dispose();
        var token = await ApiBank.ObterTokenAsync(client, emailPagador);
        var pagador = new ContaTeste(emailPagador, cpfPagador, Guid.Empty, Guid.Empty, token);

        using (var consulta = await ApiTransferencias.PostComTokenAsync(client, token, ApiTransferencias.ConsultarDestinatario, new { documento = cnpjRecebedor }))
        {
            Assert.Equal(System.Net.HttpStatusCode.OK, consulta.StatusCode);
        }

        Guid transferenciaId;
        using (var transferencia = await ApiTransferencias.TransferirAsync(client, pagador, Dados.CnpjComMascara(cnpjRecebedor), 2m))
        {
            Assert.Equal(System.Net.HttpStatusCode.Created, transferencia.StatusCode);
            transferenciaId = (await ApiBank.LerJsonAsync(transferencia)).GetProperty("transferenciaId").GetGuid();
        }

        // Consulta por identificador (spec 008): pagador, recebedor, terceiro e identificador inválido.
        var tokenRecebedor = await ApiBank.ObterTokenAsync(client, emailRecebedor);
        var terceiro = await ApiTransferencias.CriarPfAsync(client);
        foreach (var (tokenConsulta, id) in new[] { (token, transferenciaId.ToString()), (tokenRecebedor, transferenciaId.ToString()), (terceiro.Token, transferenciaId.ToString()), (token, "abc") })
        {
            (await ApiTransferencias.GetComTokenAsync(client, tokenConsulta, $"/api/v1/transferencias/{id}")).Dispose();
        }

        (await ApiTransferencias.TransferirAsync(client, pagador, cnpjRecebedor, 100m)).Dispose();
        // Spec 009: recusa por limite (padrão R$ 1.000,00 por operação) e consulta de limites.
        (await ApiTransferencias.TransferirAsync(client, pagador, cnpjRecebedor, 1000.01m)).Dispose();
        (await ApiTransferencias.GetComTokenAsync(client, token, "/api/v1/transferencias/limites")).Dispose();
        (await ApiTransferencias.GetComTokenAsync(client, token, "/api/v1/transferencias/extrato")).Dispose();

        ForcarExportacao();

        var textos = TextosExportados();
        string[] sensiveis = [cpfPagador, Dados.CpfComMascara(cpfPagador), cnpjRecebedor, Dados.CnpjComMascara(cnpjRecebedor), emailPagador, emailRecebedor, "Pagadora Reservada", "Recebedora Reservada", token];
        foreach (var sensivel in sensiveis)
        {
            Assert.DoesNotContain(textos, t => t.Contains(sensivel, StringComparison.OrdinalIgnoreCase));
        }

        AssertMetrica("bank.transferencias.concluidas", "tipo_destino", "PessoaJuridica");
        AssertMetrica("bank.transferencias.recusadas", "motivo", "saldo-insuficiente");
        AssertMetrica("bank.transferencias.destinatario.consultas", "resultado", "encontrado");

        // Spec 008, FR-007: consultas por resultado, só com o rótulo "resultado" (nunca o identificador).
        foreach (var resultado in new[] { "encontrada", "nao-encontrada", "invalida" })
        {
            AssertMetrica("bank.transferencias.consultas", "resultado", resultado);
        }

        Assert.All(factory.Medicoes.Where(m => m.Nome == "bank.transferencias.consultas"), m => Assert.Equal(["resultado"], m.Tags.Keys));

        // Spec 009, FR-015 e R7: recusa por limite com tipo_limite; consulta de limites por resultado.
        Assert.Contains(factory.Medicoes, m => m.Nome == "bank.transferencias.recusadas"
            && m.Tags.GetValueOrDefault("motivo") == "limite-excedido" && m.Tags.GetValueOrDefault("tipo_limite") == "PorOperacao");
        AssertMetrica("bank.transferencias.limites.consultas", "resultado", "consultada");
        Assert.Contains(textos, t => t.Contains("Transferência recusada por limite", StringComparison.Ordinal));
    }

    /// <summary>
    /// Cobrança direcionada, aprovação e caixa de notificações (specs/028-notificacoes-clientes, T072): nem documento,
    /// nem número de cartão, nem nomes, nem o texto da notificação na telemetria da API.
    /// </summary>
    [Fact]
    public async Task CobrancaDirecionadaENotificacoes_NaoExpoemDadosSensiveis()
    {
        using var client = factory.CreateClient();
        factory.IniciarCapturaDeMetricas();
        var emailPf = Dados.Email();
        var cpf = Dados.Cpf();
        (await client.PostAsJsonAsync(ApiBank.Registrar, new { nomeCompleto = "Destinataria Reservada", email = emailPf, documento = cpf, tipoConta = "PessoaFisica", senha = Dados.SenhaValida }, Ct)).Dispose();
        var emailPj = Dados.Email();
        (await client.PostAsJsonAsync(ApiBank.Registrar, new { nomeCompleto = "Lojista Reservada Ltda", email = emailPj, documento = Dados.CnpjAlfanumerico(), tipoConta = "PessoaJuridica", senha = Dados.SenhaValida }, Ct)).Dispose();
        var pf = new ContaTeste(emailPf, cpf, Guid.Empty, Guid.Empty, await ApiBank.ObterTokenAsync(client, emailPf));
        var pj = new ContaTeste(emailPj, string.Empty, Guid.Empty, Guid.Empty, await ApiBank.ObterTokenAsync(client, emailPj));
        var cartao = await ApiCartoes.EmitirCartaoAsync(client, pf);

        var cobranca = (await ApiCartoes.PostOkAsync(client, pj.Token, ApiCartoes.Cobrancas,
            new { valor = 80m, descricao = "Pedido reservado", destinatarioDocumento = Dados.CpfComMascara(cpf) }, status: System.Net.HttpStatusCode.Created)).GetProperty("cobrancaId").GetGuid();
        (await ApiTransferencias.GetComTokenAsync(client, pf.Token, $"{ApiCartoes.Cobrancas}/{cobranca}")).Dispose();
        await ApiCartoes.PostOkAsync(client, pf.Token, $"{ApiCartoes.Cobrancas}/{cobranca}/aprovar", new { parcelas = 1 }, Guid.NewGuid());

        // Lista de recebidas, recusa e cancelamento (specs/030-cobrancas-recebidas, T057).
        foreach (var (token, acao) in new[] { (pf.Token, "recusar"), (pj.Token, "cancelar") })
        {
            var outra = (await ApiCartoes.PostOkAsync(client, pj.Token, ApiCartoes.Cobrancas,
                new { valor = 20m, descricao = "Pedido reservado", destinatarioDocumento = cpf, prazoDias = 3 }, status: System.Net.HttpStatusCode.Created)).GetProperty("cobrancaId").GetGuid();
            await ApiCartoes.PostOkAsync(client, token, $"{ApiCartoes.Cobrancas}/{outra}/{acao}");
        }

        await ApiCartoes.GetOkAsync(client, pf.Token, $"{ApiCartoes.Cobrancas}/recebidas?situacao=recusadas");
        (await ApiTransferencias.GetComTokenAsync(client, pf.Token, ApiNotificacoes.Notificacoes)).Dispose();
        (await ApiTransferencias.GetComTokenAsync(client, pf.Token, ApiNotificacoes.Contagem)).Dispose();

        ForcarExportacao();

        var textos = TextosExportados();
        // Sem o CVV: com 3 dígitos, ele aparece por acaso em qualquer texto (durações, ids); o número cobre o cartão.
        string[] sensiveis = [cpf, Dados.CpfComMascara(cpf), cartao.Numero, emailPf, emailPj, "Destinataria Reservada", "Lojista Reservada", "Pedido reservado", "enviou uma cobrança"];
        foreach (var sensivel in sensiveis)
        {
            Assert.DoesNotContain(textos, t => t.Contains(sensivel, StringComparison.OrdinalIgnoreCase));
        }

        Assert.Contains(factory.Medicoes, m => m.Nome == "bank.cobrancas.autorizacoes" && m.Tags.GetValueOrDefault("origem") == "aprovacao");
        Assert.Contains(factory.Medicoes, m => m.Nome == "bank.cobrancas.recusadas");
        Assert.All(factory.Medicoes.Where(m => m.Nome.StartsWith("bank.", StringComparison.Ordinal)),
            m => Assert.DoesNotContain(m.Tags.Values, v => v is not null && (v.Contains(cpf, StringComparison.Ordinal) || v.Contains("Reservad", StringComparison.Ordinal))));
    }

    private void ForcarExportacao()
    {
        factory.Services.GetRequiredService<TracerProvider>().ForceFlush();
        factory.Services.GetRequiredService<LoggerProvider>().ForceFlush();
    }

    private List<string> TextosExportados()
    {
        var textos = new List<string>();

        foreach (var log in factory.Logs.Copiar())
        {
            textos.Add(log.FormattedMessage ?? string.Empty);
            textos.Add(log.Body ?? string.Empty);
            textos.Add(log.Exception?.ToString() ?? string.Empty);
            textos.AddRange(log.Attributes?.Select(a => $"{a.Key}={a.Value}") ?? []);
        }

        foreach (var span in factory.Spans.Copiar())
        {
            textos.Add(span.DisplayName);
            textos.AddRange(span.TagObjects.Select(t => $"{t.Key}={t.Value}"));
        }

        return textos;
    }

    private void AssertMetrica(string nome, string tag, string valor)
    {
        Assert.Contains(factory.Medicoes, m => m.Nome == nome && m.Tags.TryGetValue(tag, out var v) && v == valor && m.Valor > 0);
    }
}
