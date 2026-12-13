using System.Text;
using System.Text.Json.Nodes;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Infrastructure.Mensageria;
using Bank.SharedKernel.Mensageria.Transporte;
using RabbitMQ.Client;

namespace Bank.UnitTests.Modulos.Notificacoes;

/// <summary>Leitura de <c>cobranca.emitida</c> v1 (specs/028-notificacoes-clientes, contracts/eventos.md §1; T059).</summary>
public class LeitorCobrancaEmitidaTests
{
    private static readonly Guid EventoId = Guid.CreateVersion7();
    private static readonly Guid DestinatarioId = Guid.CreateVersion7();

    private static JsonObject Completo() => new()
    {
        ["eventoId"] = EventoId,
        ["tipoEvento"] = "CobrancaEmitida",
        ["versao"] = 1,
        ["cobrancaId"] = Guid.CreateVersion7(),
        ["lojistaUsuarioId"] = Guid.CreateVersion7(),
        ["lojistaNome"] = "Loja Exemplo Ltda",
        ["destinatarioUsuarioId"] = DestinatarioId,
        ["valor"] = 250.00m,
        ["moeda"] = "BRL",
        ["ocorridoEm"] = "2026-12-12T15:00:00+00:00",
    };

    private static BasicProperties Propriedades(string? tipo = "cobranca.emitida", int? versao = 1) => new()
    {
        MessageId = EventoId.ToString(),
        Type = tipo,
        Headers = versao is null ? null : new Dictionary<string, object?> { ["versao"] = versao.Value },
    };

    private static LeituraMensagem<NotificacaoCobrancaEmitida> Ler(JsonNode? corpo, BasicProperties? propriedades = null) =>
        LeitorCobrancaEmitida.Ler(MensagemRabbitMq.De(Encoding.UTF8.GetBytes(corpo?.ToJsonString() ?? "null"), propriedades ?? Propriedades()));

    [Fact]
    public void Completo_Valido()
    {
        var leitura = Ler(Completo());

        Assert.True(leitura.Valida);
        var conteudo = leitura.Conteudo!;
        Assert.Equal((EventoId, DestinatarioId, "Loja Exemplo Ltda", 250.00m),
            (conteudo.EventoId.Valor, conteudo.DestinatarioUsuarioId!.Value.Valor, conteudo.LojistaNome, conteudo.Valor));
    }

    [Fact]
    public void SemDestinatario_PorLink_Valido()
    {
        var corpo = Completo();
        corpo.Remove("destinatarioUsuarioId");

        var leitura = Ler(corpo);

        Assert.True(leitura.Valida);
        Assert.Null(leitura.Conteudo!.DestinatarioUsuarioId);
    }

    [Theory]
    [InlineData("eventoId")]
    [InlineData("cobrancaId")]
    [InlineData("lojistaUsuarioId")]
    [InlineData("lojistaNome")]
    [InlineData("valor")]
    [InlineData("moeda")]
    [InlineData("ocorridoEm")]
    public void CampoObrigatorioAusente_Invalida(string campo)
    {
        var corpo = Completo();
        corpo.Remove(campo);

        var leitura = Ler(corpo);

        Assert.False(leitura.Valida);
        Assert.Contains(campo, leitura.Erro, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("moeda", "USD")]
    [InlineData("destinatarioUsuarioId", "00000000-0000-0000-0000-000000000000")]
    public void ValorForaDoContrato_Invalida(string campo, string valor)
    {
        var corpo = Completo();
        corpo[campo] = valor;

        Assert.False(Ler(corpo).Valida);
    }

    [Fact]
    public void TipoDiferente_VersaoNaoSuportada_OuCorpoInvalido_Invalida()
    {
        Assert.False(Ler(Completo(), Propriedades("cobranca.paga")).Valida);
        Assert.False(Ler(Completo(), Propriedades(versao: 2)).Valida);
        Assert.False(Ler(null).Valida);
        Assert.False(LeitorCobrancaEmitida.Ler(MensagemRabbitMq.De(Encoding.UTF8.GetBytes("{não é json"), Propriedades())).Valida);
    }
}
