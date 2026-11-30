using Bank.SharedKernel.Aplicacao;

namespace Bank.UnitTests.SharedKernel;

/// <summary>Resultado da leitura de uma entrega (specs/023-modulo-notificacoes, research R3; contracts/entrada-de-eventos.md).</summary>
public class LeituraDeEventoTests
{
    [Fact]
    public void Ok_EhValida_ComEventoIdEConteudo()
    {
        var eventoId = Guid.CreateVersion7();
        var conteudo = new object();

        var leitura = LeituraDeEvento.Ok(eventoId, conteudo);

        Assert.True(leitura.Valida);
        Assert.Equal(eventoId, leitura.EventoId);
        Assert.Same(conteudo, leitura.Conteudo);
        Assert.Null(leitura.Erro);
    }

    [Fact]
    public void Invalida_NaoEhValida_GuardaOMotivoEOEventoId()
    {
        var eventoId = Guid.CreateVersion7();

        var leitura = LeituraDeEvento.Invalida("Corpo vazio.", eventoId);

        Assert.False(leitura.Valida);
        Assert.Equal("Corpo vazio.", leitura.Erro);
        Assert.Equal(eventoId, leitura.EventoId);
        Assert.Null(leitura.Conteudo);
    }

    [Fact]
    public void Invalida_SemEventoId_DeixaOEventoIdNulo()
    {
        var leitura = LeituraDeEvento.Invalida("Tipo de evento desconhecido: 'x'.");

        Assert.False(leitura.Valida);
        Assert.Null(leitura.EventoId);
    }

    [Fact]
    public void Ok_ComConteudoNulo_Lanca() =>
        Assert.Throws<ArgumentNullException>(() => LeituraDeEvento.Ok(Guid.CreateVersion7(), null!));
}
