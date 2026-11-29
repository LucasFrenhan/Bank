using Bank.Domain.Carteiras;
using Bank.Domain.Recebiveis;
using Bank.Domain.Transferencias;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;

namespace Bank.UnitTests.Domain;

/// <summary>
/// Origem gravada por cada fábrica de lançamento (specs/019-modulo-contas, FR-015; research R2 e R3): a abertura não tem
/// origem; transferência, pagamento de fatura e crédito de recebível registram o tipo e o identificador da operação.
/// </summary>
public class LancamentoOrigemTests
{
    private static readonly DateTimeOffset Agora = CartoesDeTeste.Agora;

    [Fact]
    public void Abertura_SemOrigem()
    {
        var abertura = Lancamento.Abertura(CarteiraId.Novo(Agora), 10m, Agora);

        Assert.Equal((null as TipoOrigem?, null as OrigemId?), (abertura.TipoOrigem, abertura.OrigemId));
    }

    [Fact]
    public void Transferencia_SaidaEEntradaComAOrigemDaTransferencia()
    {
        var execucao = Transferencia.Executar(
            NovaCarteira(10m), NovaCarteira(0m), ValorTransferencia.Criar(1m).Valor, null, Guid.NewGuid(), Agora, new NomesTitulares("A", "B")).Valor;

        var origem = (TipoOrigem.Transferencia as TipoOrigem?, OrigemId.De(execucao.Transferencia.Id.Valor) as OrigemId?);
        Assert.Equal(origem, (execucao.Saida.TipoOrigem, execucao.Saida.OrigemId));
        Assert.Equal(origem, (execucao.Entrada.TipoOrigem, execucao.Entrada.OrigemId));
    }

    [Fact]
    public void PagamentoFatura_ComAOrigemDaFatura()
    {
        var cartao = CartoesDeTeste.Cartao();
        var fatura = CartoesDeTeste.Fatura(cartao);
        fatura.Lancar(CartoesDeTeste.Pagar(CartoesDeTeste.Cobranca(1000m), cartao, fatura).Compra, Agora);
        fatura.Liberar(new DateOnly(2026, 12, 8), Agora);
        fatura.Pagar(new DateOnly(2026, 12, 20), 15m, Guid.NewGuid(), Agora);

        var lancamento = Lancamento.DePagamentoFatura(CarteiraId.Novo(Agora), fatura, Agora);

        Assert.Equal((TipoOrigem.Fatura as TipoOrigem?, OrigemId.De(fatura.Id.Valor) as OrigemId?), (lancamento.TipoOrigem, lancamento.OrigemId));
    }

    [Fact]
    public void Recebivel_LiquidadoEAntecipado_ComAOrigemDoRecebivel()
    {
        var liquidado = Recebivel.Criar(CartoesDeTeste.Cobranca(), CartoesDeTeste.Hoje, Agora);
        liquidado.Liquidar(liquidado.DataPrevista, Agora);
        var antecipado = Recebivel.Criar(CartoesDeTeste.Cobranca(), CartoesDeTeste.Hoje, Agora);
        antecipado.Antecipar(CartoesDeTeste.Hoje, Guid.NewGuid(), Agora);

        foreach (var recebivel in new[] { liquidado, antecipado })
        {
            var lancamento = Lancamento.DeRecebivel(recebivel, "Café", Agora);
            Assert.Equal((TipoOrigem.Recebivel as TipoOrigem?, OrigemId.De(recebivel.Id.Valor) as OrigemId?), (lancamento.TipoOrigem, lancamento.OrigemId));
        }
    }

    private static Carteira NovaCarteira(decimal saldo) =>
        UsuarioComCarteira.Criar(
            "Titular", Email.Criar($"{Guid.NewGuid():N}@exemplo.com.br").Valor, Documento.Criar("52998224725", TipoConta.PessoaFisica).Valor, "hash",
            ContasDeTeste.Corrente(), saldo, Agora).Carteira;
}
