using System.Text;
using Bank.SharedKernel.Mensageria.Transporte;
using RabbitMQ.Client;

namespace Bank.UnitTests.Mensageria;

/// <summary>
/// Entrega do RabbitMQ → <c>MensagemDeEvento</c> (specs/023-modulo-notificacoes, research R4): tipo, id e versão do
/// cabeçalho lidos como os leitores liam antes, e o corpo repassado sem cópia.
/// </summary>
public class MensagemRabbitMqTests
{
    private static readonly ReadOnlyMemory<byte> Corpo = Encoding.UTF8.GetBytes("{\"versao\":1}");

    private static BasicProperties Propriedades(IDictionary<string, object?>? headers) => new()
    {
        Type = "transferencia.concluida",
        MessageId = "0193a8a0-0000-7000-8000-000000000001",
        Headers = headers,
    };

    [Fact]
    public void LeTipoIdEVersaoDoCabecalho()
    {
        var mensagem = MensagemRabbitMq.De(Corpo, Propriedades(new Dictionary<string, object?> { ["versao"] = 1 }));

        Assert.Equal("transferencia.concluida", mensagem.Tipo);
        Assert.Equal("0193a8a0-0000-7000-8000-000000000001", mensagem.IdDaMensagem);
        Assert.Equal(1, mensagem.VersaoNoCabecalho);
    }

    [Fact]
    public void CorpoRepassadoSemCopia()
    {
        var mensagem = MensagemRabbitMq.De(Corpo, Propriedades(null));

        Assert.True(mensagem.Corpo.Equals(Corpo));
    }

    [Fact]
    public void SemHeaders_VersaoNula() =>
        Assert.Null(MensagemRabbitMq.De(Corpo, Propriedades(null)).VersaoNoCabecalho);

    [Fact]
    public void SemCabecalhoVersao_VersaoNula() =>
        Assert.Null(MensagemRabbitMq.De(Corpo, Propriedades(new Dictionary<string, object?>())).VersaoNoCabecalho);

    [Fact]
    public void CabecalhoVersaoNulo_VersaoNula() =>
        Assert.Null(MensagemRabbitMq.De(Corpo, Propriedades(new Dictionary<string, object?> { ["versao"] = null })).VersaoNoCabecalho);

    [Theory]
    [MemberData(nameof(OutrosTiposNumericos))]
    public void CabecalhoEmOutroTipo_MesmoValorDeCabecalhosMensagem(object valor, int? esperado)
    {
        var headers = new Dictionary<string, object?> { ["versao"] = valor };

        var mensagem = MensagemRabbitMq.De(Corpo, Propriedades(headers));

        Assert.Equal(esperado, mensagem.VersaoNoCabecalho);
        Assert.Equal(CabecalhosMensagem.LerInteiro(headers, CabecalhosMensagem.Versao), mensagem.VersaoNoCabecalho);
    }

    public static TheoryData<object, int?> OutrosTiposNumericos() => new()
    {
        { 2L, 2 },
        { (short)1, 1 },
        { (byte)1, 1 },
        { Encoding.UTF8.GetBytes("1"), 1 },
        { "2", 2 },
        { Encoding.UTF8.GetBytes("x"), null },
        { 1.5d, null },
    };
}
