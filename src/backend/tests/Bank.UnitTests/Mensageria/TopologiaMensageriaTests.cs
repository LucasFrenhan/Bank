using Bank.SharedKernel.Mensageria.Transporte;
using Bank.Modulos.Notificacoes.Infrastructure.Mensageria;
using Bank.SharedKernel.Aplicacao;

namespace Bank.UnitTests.Mensageria;

/// <summary>
/// Nomes e argumentos da topologia (specs/010-mensageria-rabbitmq, FR-006; contracts/topologia-e-mensagens.md),
/// derivados das assinaturas declaradas pelos módulos (specs/024-remover-nucleo-antigo, research R4;
/// contracts/assinatura-de-eventos.md).
/// </summary>
public class TopologiaMensageriaTests
{
    private static readonly AssinaturaDeEventos Teste = new("x-consumidor", "dominio.teste.fila", "teste.ocorrido", ComFilasEspera: true);

    [Theory]
    [InlineData("notificacoes.transferencias.fila", 1000, "notificacoes.transferencias.espera.1000")]
    [InlineData("notificacoes.transferencias.fila", 4000, "notificacoes.transferencias.espera.4000")]
    [InlineData("outra", 100, "outra.espera.100")]
    public void FilaEspera_TrocaOSufixo(string fila, int intervalo, string esperado)
    {
        Assert.Equal(esperado, TopologiaMensageria.FilaEspera(fila, intervalo));
    }

    [Fact]
    public void NomesDerivados_DaAssinatura()
    {
        Assert.Equal("dominio.teste.dlq", TopologiaMensageria.FilaDlq(Teste));
        Assert.Equal("teste.ocorrido.dlq", TopologiaMensageria.RoutingKeyDlq(Teste));
        Assert.Equal("dominio.teste.espera.2000", TopologiaMensageria.FilaEspera(Teste.Fila, 2000));
    }

    [Fact]
    public void FilaPrincipal_TemDeadLetterParaADlx()
    {
        var argumentos = TopologiaMensageria.ArgumentosFilaPrincipal(AssinaturasNotificacoes.Transferencias);

        Assert.Equal("banco.eventos.dlx", argumentos["x-dead-letter-exchange"]);
        Assert.Equal("transferencia.concluida.dlq", argumentos["x-dead-letter-routing-key"]);
        Assert.Equal(2, argumentos.Count);
    }

    [Fact]
    public void FilaEspera_DevolveAFilaPrincipalPelaExchangePadrao()
    {
        var argumentos = TopologiaMensageria.ArgumentosFilaEspera(AssinaturasNotificacoes.Transferencias, 2000);

        Assert.Equal(2000, argumentos["x-message-ttl"]);
        Assert.Equal(string.Empty, argumentos["x-dead-letter-exchange"]);
        Assert.Equal("notificacoes.transferencias.fila", argumentos["x-dead-letter-routing-key"]);
        Assert.Equal(3, argumentos.Count);
    }

    [Fact]
    public void AssinaturasDeNotificacoes_DerivamOsNomesDoContrato()
    {
        AssinaturaDeEventos[] assinaturas = [AssinaturasNotificacoes.Transferencias, AssinaturasNotificacoes.Cobrancas, AssinaturasNotificacoes.CobrancasRecusadas, AssinaturasNotificacoes.CobrancasExpiradas, AssinaturasNotificacoes.CobrancasCanceladas];

        Assert.Equal(
            [("notificacoes.transferencias.fila", "transferencia.concluida", "notificacoes.transferencias.dlq", "transferencia.concluida.dlq", true),
             ("notificacoes.cobrancas.fila", "cobranca.paga", "notificacoes.cobrancas.dlq", "cobranca.paga.dlq", true),
             ("notificacoes.cobrancas-recusadas.fila", "cobranca.recusada", "notificacoes.cobrancas-recusadas.dlq", "cobranca.recusada.dlq", true),
             ("notificacoes.cobrancas-expiradas.fila", "cobranca.expirada", "notificacoes.cobrancas-expiradas.dlq", "cobranca.expirada.dlq", true),
             ("notificacoes.cobrancas-canceladas.fila", "cobranca.cancelada", "notificacoes.cobrancas-canceladas.dlq", "cobranca.cancelada.dlq", true)],
            assinaturas.Select(a => (a.Fila, a.RoutingKey, TopologiaMensageria.FilaDlq(a), TopologiaMensageria.RoutingKeyDlq(a), a.ComFilasEspera)));
        Assert.Equal(
            ["notificacoes-transferencias", "notificacoes-cobrancas", "notificacoes-cobrancas-recusadas", "notificacoes-cobrancas-expiradas", "notificacoes-cobrancas-canceladas"],
            assinaturas.Select(a => a.NomeConsumidor));
        Assert.Equal(("banco.eventos.topic", "banco.eventos.dlx"), (TopologiaMensageria.ExchangeEventos, TopologiaMensageria.ExchangeDlx));
    }

    [Fact]
    public void IntervalosDaAssinatura_SubstituemOPadrao_ESemElesValeOPadrao()
    {
        int[] padrao = [1000, 2000, 4000];
        var propria = Teste with { IntervalosNovaTentativaMs = [5000, 30000, 3600000, 3600000] };

        Assert.Equal(padrao, TopologiaMensageria.Intervalos(Teste, padrao));
        Assert.Equal([5000, 30000, 3600000, 3600000], TopologiaMensageria.Intervalos(propria, padrao));

        // Uma fila de espera por intervalo distinto (specs/025-bandeira-externa, R7).
        Assert.Equal(
            ["dominio.teste.espera.5000", "dominio.teste.espera.30000", "dominio.teste.espera.3600000"],
            TopologiaMensageria.Intervalos(propria, padrao).Distinct().Select(i => TopologiaMensageria.FilaEspera(propria.Fila, i)));
    }
}
