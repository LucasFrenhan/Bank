using System.Text;
using System.Text.Json.Nodes;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Infrastructure.Mensageria;
using Bank.SharedKernel.Mensageria.Transporte;
using RabbitMQ.Client;

namespace Bank.UnitTests.Modulos.Notificacoes;

/// <summary>
/// Leitura de <c>cartoes.fatura-liberada</c> e <c>cartoes.lembrete-vencimento-gerado</c> v1
/// (specs/028-notificacoes-clientes, contracts/eventos.md §2 a §4; T037).
/// </summary>
public class LeitorEventoFaturaTests
{
    private static readonly Guid EventoId = Guid.CreateVersion7();
    private static readonly Guid FaturaId = Guid.CreateVersion7();
    private static readonly Guid TitularId = Guid.CreateVersion7();

    public static TheoryData<string> Tipos => ["cartoes.fatura-liberada", "cartoes.lembrete-vencimento-gerado"];

    private static JsonObject Completo(string tipo) => new()
    {
        ["eventoId"] = EventoId,
        ["tipoEvento"] = tipo == "cartoes.fatura-liberada" ? "FaturaLiberada" : "LembreteVencimentoGerado",
        ["versao"] = 1,
        ["faturaId"] = FaturaId,
        ["cartaoId"] = Guid.CreateVersion7(),
        ["titularUsuarioId"] = TitularId,
        ["ultimosDigitosCartao"] = "1234",
        ["competencia"] = "2026-12",
        ["valor"] = 1234.56m,
        ["moeda"] = "BRL",
        ["vencimento"] = "2027-01-11",
        ["ocorridoEm"] = "2026-12-08T03:00:00+00:00",
    };

    private static BasicProperties Propriedades(string? tipo, int? versao = 1) => new()
    {
        MessageId = EventoId.ToString(),
        Type = tipo,
        Headers = versao is null ? null : new Dictionary<string, object?> { ["versao"] = versao.Value },
    };

    private static LeituraMensagem<NotificacaoFatura> Ler(string tipo, JsonNode? corpo, BasicProperties? propriedades = null)
    {
        var mensagem = MensagemRabbitMq.De(Encoding.UTF8.GetBytes(corpo?.ToJsonString() ?? "null"), propriedades ?? Propriedades(tipo));
        return tipo == "cartoes.fatura-liberada" ? LeitorFaturaLiberada.Ler(mensagem) : LeitorLembreteVencimento.Ler(mensagem);
    }

    [Theory]
    [MemberData(nameof(Tipos))]
    public void Completo_Valido(string tipo)
    {
        var leitura = Ler(tipo, Completo(tipo));

        Assert.True(leitura.Valida);
        var conteudo = leitura.Conteudo!;
        Assert.Equal((EventoId, FaturaId, TitularId, "1234"), (conteudo.EventoId.Valor, conteudo.FaturaId.Valor, conteudo.TitularUsuarioId.Valor, conteudo.UltimosDigitosCartao));
        Assert.Equal((new DateOnly(2026, 12, 1), 1234.56m, new DateOnly(2027, 1, 11)), (conteudo.Competencia, conteudo.Valor, conteudo.Vencimento));
    }

    [Theory]
    [InlineData("cartoes.fatura-liberada", "eventoId")]
    [InlineData("cartoes.fatura-liberada", "faturaId")]
    [InlineData("cartoes.fatura-liberada", "cartaoId")]
    [InlineData("cartoes.fatura-liberada", "titularUsuarioId")]
    [InlineData("cartoes.fatura-liberada", "ultimosDigitosCartao")]
    [InlineData("cartoes.fatura-liberada", "competencia")]
    [InlineData("cartoes.lembrete-vencimento-gerado", "valor")]
    [InlineData("cartoes.lembrete-vencimento-gerado", "moeda")]
    [InlineData("cartoes.lembrete-vencimento-gerado", "vencimento")]
    [InlineData("cartoes.lembrete-vencimento-gerado", "ocorridoEm")]
    public void CampoObrigatorioAusente_Invalida(string tipo, string campo)
    {
        var corpo = Completo(tipo);
        corpo.Remove(campo);

        var leitura = Ler(tipo, corpo);

        Assert.False(leitura.Valida);
        Assert.Contains(campo, leitura.Erro, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("moeda", "USD")]
    [InlineData("ultimosDigitosCartao", "123")]
    [InlineData("ultimosDigitosCartao", "1234567812345678")]
    [InlineData("ultimosDigitosCartao", "12a4")]
    [InlineData("competencia", "12/2026")]
    [InlineData("competencia", "2026-13")]
    public void ValorForaDoContrato_Invalida(string campo, string valor)
    {
        var corpo = Completo("cartoes.fatura-liberada");
        corpo[campo] = valor;

        Assert.False(Ler("cartoes.fatura-liberada", corpo).Valida);
    }

    [Theory]
    [MemberData(nameof(Tipos))]
    public void TipoTrocado_VersaoNaoSuportada_OuCorpoInvalido_Invalida(string tipo)
    {
        var outro = tipo == "cartoes.fatura-liberada" ? "cartoes.lembrete-vencimento-gerado" : "cartoes.fatura-liberada";

        Assert.False(Ler(tipo, Completo(tipo), Propriedades(outro)).Valida);
        Assert.False(Ler(tipo, Completo(tipo), Propriedades(tipo, versao: 2)).Valida);
        Assert.False(Ler(tipo, null).Valida);
        var mensagem = MensagemRabbitMq.De(Encoding.UTF8.GetBytes("{não é json"), Propriedades(tipo));
        Assert.False((tipo == "cartoes.fatura-liberada" ? LeitorFaturaLiberada.Ler(mensagem) : LeitorLembreteVencimento.Ler(mensagem)).Valida);
    }

    [Fact]
    public void Motivo_NaoRepeteDadosDoCorpo()
    {
        var corpo = Completo("cartoes.fatura-liberada");
        corpo["ultimosDigitosCartao"] = "4111111111111111";

        var leitura = Ler("cartoes.fatura-liberada", corpo);

        Assert.DoesNotContain("4111", leitura.Erro, StringComparison.Ordinal);
    }
}
