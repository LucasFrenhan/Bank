using Bank.Modulos.Transferencias.Domain;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.UnitTests.Domain.Transferencias;

/// <summary>
/// Regras da transferência (spec 006: RN-03, RN-06; FR-006): autotransferência, transferência gravada e evento. Saldo,
/// débito, crédito e lançamentos são de Contas desde a specs/019-modulo-contas (research R5): as asserções foram para
/// CarteiraTests e LancamentoMovimentacaoTests, no módulo (unidade dividida, FR-025).
/// </summary>
public class TransferenciaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 17, 18, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Executar_GeraTransferenciaEEvento()
    {
        var origem = NovaCarteira(10m);
        var destino = NovaCarteira(0m);
        var chave = Guid.NewGuid();

        var execucao = Transferencia.Executar(origem, destino, ValorMonetario.Criar(4.5m).Valor, "Almoço", chave, Agora, new NomesTitulares("Ana Pagadora", "Loja Recebedora")).Valor;

        var transferencia = execucao.Transferencia;
        Assert.Equal(StatusTransferencia.Concluida, transferencia.Status);
        Assert.Equal(chave, transferencia.ChaveIdempotencia);
        Assert.Equal((origem.CarteiraId, destino.CarteiraId, 4.5m, "Almoço", Agora), (transferencia.CarteiraOrigemId, transferencia.CarteiraDestinoId, transferencia.Valor, transferencia.Descricao, transferencia.CriadoEm));

        var evento = execucao.Evento;
        Assert.Equal((transferencia.Id, origem.UsuarioId, destino.UsuarioId, 4.5m, Agora), (evento.TransferenciaId, evento.PagadorUsuarioId, evento.RecebedorUsuarioId, evento.Valor, evento.OcorridoEm));
        Assert.Equal(7, evento.EventoId.Valor.Version);
        Assert.Equal(("Ana Pagadora", "Loja Recebedora", "Almoço"), (evento.PagadorNome, evento.RecebedorNome, evento.Descricao));
    }

    [Fact]
    public void Executar_ParaAPropriaCarteira_Autotransferencia()
    {
        var carteira = NovaCarteira(10m);

        var resultado = Transferencia.Executar(carteira, carteira, ValorMonetario.Criar(1m).Valor, null, Guid.NewGuid(), Agora, new NomesTitulares("A", "B"));

        Assert.Equal(ErrosTransferencia.Autotransferencia, Assert.Single(resultado.Erros));
    }

    /// <summary>Carteira como o bloqueio de Contas a devolve.</summary>
    private static CarteiraBloqueada NovaCarteira(decimal saldo) => new(CarteiraId.Novo(Agora), UsuarioId.Novo(Agora), saldo);
}
