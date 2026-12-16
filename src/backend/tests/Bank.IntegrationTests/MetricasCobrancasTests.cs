using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using static Bank.IntegrationTests.ApiCartoes;

namespace Bank.IntegrationTests;

/// <summary>
/// Nomes, unidades, descrições e tags das métricas de cobranças, recebíveis e da liquidação iguais aos da <c>main</c>
/// antes da extração (specs/022-modulo-cobrancas, FR-005, FR-017, SC-002; research R10). Os valores esperados são os de
/// <c>MetricasCobrancas</c> e <c>MetricasProcessamento</c> na <c>main</c>, escritos aqui por extenso.
/// </summary>
public sealed class MetricasCobrancasTests(CartoesApiFactory factory) : IClassFixture<CartoesApiFactory>, IDisposable
{
    private readonly ConcurrentDictionary<(string Medidor, string Nome), (string? Unidade, string? Descricao)> _instrumentos = new();
    private readonly ConcurrentQueue<(string Nome, Dictionary<string, string?> Tags)> _medicoes = new();

    public void Dispose() => factory.Relogio.Agora = null;

    [Fact]
    public async Task EmitirCancelarPagarAnteciparELiquidar_UsamOsMesmosMedidoresEInstrumentos()
    {
        using var ouvinte = Ouvir(factory.Services.GetRequiredService<IMeterFactory>());
        using var client = factory.CreateClient();
        var lojista = await CriarLojistaAsync(factory, client);
        var cartao = await CriarPfComCartaoAsync(factory, client);

        var cancelada = await EmitirAsync(client, lojista);
        await PostOkAsync(client, lojista.Token, $"{Cobrancas}/{cancelada}/cancelar");

        // specs/030-cobrancas-recebidas
        var recusada = (await PostOkAsync(client, lojista.Token, Cobrancas,
            new { valor = 10m, descricao = "Pedido", destinatarioDocumento = cartao.Conta.Documento }, status: HttpStatusCode.Created)).GetProperty("cobrancaId").GetGuid();
        await PostOkAsync(client, cartao.Conta.Token, $"{Cobrancas}/{recusada}/recusar");

        factory.Relogio.Agora = Brasilia(2031, 3, 3, 10);
        var antecipada = await ComprarAsync(client, cartao, lojista);
        var liquidada = await ComprarAsync(client, cartao, lojista);
        var recebivel = (await RecebivelDaCobrancaAsync(client, lojista, antecipada)).GetProperty("recebivelId").GetGuid();
        using (var resposta = await AnteciparAsync(client, lojista, recebivel))
        {
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        }

        var rodada = await factory.ProcessarEmAsync(Brasilia(2031, 12, 1, 9));
        Assert.True(rodada.RecebiveisLiquidados >= 1);
        Assert.Equal("Liquidado", (await RecebivelDaCobrancaAsync(client, lojista, liquidada)).GetProperty("situacao").GetString());

        Assert.Equal(("{cobranca}", "Cobranças emitidas."), _instrumentos[("Bank.Cartoes", "bank.cobrancas.emitidas")]);
        Assert.Equal(("{cobranca}", "Cobranças canceladas."), _instrumentos[("Bank.Cartoes", "bank.cobrancas.canceladas")]);
        Assert.Equal(("{cobranca}", "Cobranças recusadas pela destinatária (specs/030-cobrancas-recebidas)."), _instrumentos[("Bank.Cartoes", "bank.cobrancas.recusadas")]);
        Assert.Equal(("{recebivel}", "Recebíveis antecipados."), _instrumentos[("Bank.Cartoes", "bank.recebiveis.antecipados")]);
        Assert.Equal(("{execucao}", "Rodadas com trabalho, por resultado."), _instrumentos[("Bank.Processamento", "bank.processamento.execucoes")]);
        Assert.Equal(("{recebivel}", "Recebíveis creditados ao lojista."), _instrumentos[("Bank.Processamento", "bank.processamento.recebiveis_liquidados")]);
        Assert.Equal(("{item}", "Itens que falharam, por etapa."), _instrumentos[("Bank.Processamento", "bank.processamento.falhas")]);
        Assert.Equal(("s", "Duração das rodadas com trabalho."), _instrumentos[("Bank.Processamento", "bank.processamento.duracao")]);

        Assert.Contains(_medicoes, m => m.Nome == "bank.cobrancas.emitidas" && m.Tags.Count == 0);
        Assert.Contains(_medicoes, m => m.Nome == "bank.cobrancas.canceladas" && m.Tags.Count == 0);
        Assert.Single(_medicoes, m => m.Nome == "bank.cobrancas.recusadas" && m.Tags.Count == 0);
        Assert.Contains(_medicoes, m => m.Nome == "bank.recebiveis.antecipados" && m.Tags.Count == 0);
        Assert.Contains(_medicoes, m => m.Nome == "bank.processamento.recebiveis_liquidados" && m.Tags.Count == 0);
        Assert.Contains(_medicoes, m => m.Nome == "bank.processamento.execucoes" && m.Tags.GetValueOrDefault("resultado") == "concluida");
    }

    /// <summary>A etapa das falhas de liquidação continua com o valor de antes.</summary>
    [Fact]
    public void FalhaDeLiquidacao_UsaAEtapaLiquidacao() =>
        Assert.Equal("liquidacao", Bank.Modulos.Cobrancas.Application.Observabilidade.MetricasProcessamentoRecebiveis.EtapaLiquidacao);

    /// <summary>Ouve só os medidores desta API (o escopo separa as fábricas que rodam em paralelo).</summary>
    private MeterListener Ouvir(IMeterFactory fabrica)
    {
        var ouvinte = new MeterListener
        {
            InstrumentPublished = (instrumento, o) =>
            {
                if (ReferenceEquals(instrumento.Meter.Scope, fabrica) && instrumento.Meter.Name is "Bank.Cartoes" or "Bank.Processamento")
                {
                    _instrumentos[(instrumento.Meter.Name, instrumento.Name)] = (instrumento.Unit, instrumento.Description);
                    o.EnableMeasurementEvents(instrumento);
                }
            },
        };
        ouvinte.SetMeasurementEventCallback<long>((i, _, tags, _) => Registrar(i.Name, tags));
        ouvinte.SetMeasurementEventCallback<double>((i, _, tags, _) => Registrar(i.Name, tags));
        ouvinte.Start();
        return ouvinte;
    }

    private void Registrar(string nome, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var copia = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var tag in tags)
        {
            copia[tag.Key] = tag.Value?.ToString();
        }

        _medicoes.Enqueue((nome, copia));
    }
}
