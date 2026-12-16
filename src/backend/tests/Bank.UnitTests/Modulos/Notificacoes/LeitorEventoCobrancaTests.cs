using System.Text;
using System.Text.Json.Nodes;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Infrastructure.Mensageria;
using Bank.SharedKernel.Mensageria.Transporte;
using RabbitMQ.Client;

namespace Bank.UnitTests.Modulos.Notificacoes;

/// <summary>Leitura dos eventos de encerramento de cobrança v1 (specs/030-cobrancas-recebidas, contracts/eventos.md; T033).</summary>
public class LeitorEventoCobrancaTests
{
    private static readonly Guid EventoId = Guid.CreateVersion7();
    private static readonly Guid LojistaId = Guid.CreateVersion7();
    private static readonly Guid DestinatariaId = Guid.CreateVersion7();

    private static readonly Dictionary<string, LeitorEventoCobranca.Formato> Formatos = new[]
    {
        LeitorEventoCobranca.Recusada,
        LeitorEventoCobranca.Expirada,
        LeitorEventoCobranca.Cancelada,
    }.ToDictionary(f => f.Tipo);

    private static JsonObject Completo(string tipo)
    {
        var corpo = new JsonObject
        {
            ["eventoId"] = EventoId,
            ["versao"] = 1,
            ["cobrancaId"] = Guid.CreateVersion7(),
            ["lojistaUsuarioId"] = LojistaId,
            ["destinatarioUsuarioId"] = DestinatariaId,
            ["destinatarioNome"] = "Ana Souza",
            ["valor"] = 250.00m,
            ["moeda"] = "BRL",
            ["ocorridoEm"] = "2026-12-16T15:00:00+00:00",
        };
        if (tipo == "cobranca.expirada")
        {
            corpo["validaAte"] = "2026-12-22";
        }

        if (tipo == "cobranca.cancelada")
        {
            corpo.Remove("destinatarioNome");
            corpo["lojistaNome"] = "Loja Exemplo Ltda";
        }

        return corpo;
    }

    private static LeituraMensagem<NotificacaoEncerramentoCobranca> Ler(string tipo, string corpo, string? tipoMensagem = null, int versao = 1) =>
        LeitorEventoCobranca.Ler(
            MensagemRabbitMq.De(Encoding.UTF8.GetBytes(corpo), new BasicProperties
            {
                MessageId = EventoId.ToString(),
                Type = tipoMensagem ?? tipo,
                Headers = new Dictionary<string, object?> { ["versao"] = versao },
            }),
            Formatos[tipo]);

    [Theory]
    [InlineData("cobranca.recusada", "Ana Souza")]
    [InlineData("cobranca.expirada", "Ana Souza")]
    [InlineData("cobranca.cancelada", "Loja Exemplo Ltda")]
    public void Completo_Valido(string tipo, string contraparte)
    {
        var leitura = Ler(tipo, Completo(tipo).ToJsonString());

        Assert.True(leitura.Valida);
        var conteudo = leitura.Conteudo!;
        Assert.Equal((EventoId, LojistaId, DestinatariaId, contraparte, 250.00m),
            (conteudo.EventoId.Valor, conteudo.LojistaUsuarioId.Valor, conteudo.DestinatarioUsuarioId!.Value.Valor, conteudo.ContraparteNome, conteudo.Valor));
    }

    [Theory]
    [InlineData("cobranca.recusada", "eventoId")]
    [InlineData("cobranca.recusada", "cobrancaId")]
    [InlineData("cobranca.recusada", "lojistaUsuarioId")]
    [InlineData("cobranca.recusada", "destinatarioUsuarioId")]
    [InlineData("cobranca.recusada", "destinatarioNome")]
    [InlineData("cobranca.recusada", "valor")]
    [InlineData("cobranca.recusada", "moeda")]
    [InlineData("cobranca.recusada", "ocorridoEm")]
    [InlineData("cobranca.expirada", "destinatarioNome")]
    [InlineData("cobranca.expirada", "validaAte")]
    [InlineData("cobranca.cancelada", "lojistaUsuarioId")]
    [InlineData("cobranca.cancelada", "lojistaNome")]
    public void CampoObrigatorioAusente_Invalida(string tipo, string campo)
    {
        var corpo = Completo(tipo);
        corpo.Remove(campo);

        var leitura = Ler(tipo, corpo.ToJsonString());

        Assert.False(leitura.Valida);
        Assert.Contains(campo, leitura.Erro, StringComparison.Ordinal);
    }

    [Fact]
    public void Cancelada_PorLink_ValidaSemDestinataria()
    {
        var corpo = Completo("cobranca.cancelada");
        corpo.Remove("destinatarioUsuarioId");

        var leitura = Ler("cobranca.cancelada", corpo.ToJsonString());

        Assert.True(leitura.Valida);
        Assert.Null(leitura.Conteudo!.DestinatarioUsuarioId);

        corpo["destinatarioUsuarioId"] = Guid.Empty;
        Assert.False(Ler("cobranca.cancelada", corpo.ToJsonString()).Valida);
    }

    [Fact]
    public void TipoVersaoMoedaOuCorpoForaDoContrato_Invalida()
    {
        const string Tipo = "cobranca.recusada";
        var corpo = Completo(Tipo).ToJsonString();
        var outraMoeda = Completo(Tipo);
        outraMoeda["moeda"] = "USD";

        Assert.False(Ler(Tipo, corpo, tipoMensagem: "cobranca.paga").Valida);
        Assert.False(Ler(Tipo, corpo, versao: 2).Valida);
        Assert.False(Ler(Tipo, outraMoeda.ToJsonString()).Valida);
        Assert.False(Ler(Tipo, "null").Valida);
        Assert.False(Ler(Tipo, "{não é json").Valida);
    }
}
