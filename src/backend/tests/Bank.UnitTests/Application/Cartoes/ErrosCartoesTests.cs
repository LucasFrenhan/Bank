using Bank.Modulos.Cartoes.Contratos;
using Bank.SharedKernel;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>Motivos de recusa e os erros de cada um (specs/025-bandeira-externa, R9; contrato público de Cartões 1.1.0).</summary>
public class ErrosCartoesTests
{
    [Theory]
    [InlineData(MotivoRecusa.CartaoNaoAutorizado, 1)]
    [InlineData(MotivoRecusa.FaturaVencida, 2)]
    [InlineData(MotivoRecusa.LimiteInsuficiente, 3)]
    [InlineData(MotivoRecusa.CartaoPendenteRegistro, 4)]
    [InlineData(MotivoRecusa.ServicoPagamentoIndisponivel, 5)]
    [InlineData(MotivoRecusa.CartaoBloqueado, 6)]
    [InlineData(MotivoRecusa.RecusadaPelaBandeira, 7)]
    [InlineData(MotivoRecusa.SemCartao, 8)] // specs/028-notificacoes-clientes (T062)
    [InlineData(MotivoRecusa.CartaoVencido, 9)]
    public void Motivos_MantemNumeroENome(MotivoRecusa motivo, int valor) => Assert.Equal(valor, (int)motivo);

    [Fact]
    public void SaoNoveMotivos() => Assert.Equal(9, Enum.GetValues<MotivoRecusa>().Length);

    [Theory]
    [InlineData(MotivoRecusa.CartaoNaoAutorizado, "cartao-nao-autorizado", TipoErro.RegraDeNegocio)]
    [InlineData(MotivoRecusa.FaturaVencida, "cartao-bloqueado-fatura-vencida", TipoErro.RegraDeNegocio)]
    [InlineData(MotivoRecusa.LimiteInsuficiente, "limite-cartao-insuficiente", TipoErro.RegraDeNegocio)]
    [InlineData(MotivoRecusa.CartaoPendenteRegistro, "cartao-pendente-registro", TipoErro.RegraDeNegocio)]
    [InlineData(MotivoRecusa.ServicoPagamentoIndisponivel, "servico-pagamento-indisponivel", TipoErro.Indisponivel)]
    [InlineData(MotivoRecusa.CartaoBloqueado, "cartao-bloqueado", TipoErro.RegraDeNegocio)]
    [InlineData(MotivoRecusa.RecusadaPelaBandeira, "recusada-pela-bandeira", TipoErro.RegraDeNegocio)]
    [InlineData(MotivoRecusa.SemCartao, "sem-cartao-credito", TipoErro.RegraDeNegocio)]
    [InlineData(MotivoRecusa.CartaoVencido, "cartao-vencido", TipoErro.RegraDeNegocio)]
    public void De_DevolveOTypeEOTipoDoR9(MotivoRecusa motivo, string codigo, TipoErro tipo)
    {
        var erro = ErrosCartoes.De(motivo);

        Assert.Equal(codigo, erro.Codigo);
        Assert.Equal(tipo, erro.Tipo);
    }

    [Fact]
    public void Titulos_CobremTodos()
    {
        foreach (var motivo in Enum.GetValues<MotivoRecusa>())
        {
            Assert.NotNull(ErrosCartoes.Titulos.Obter(ErrosCartoes.De(motivo).Codigo));
        }

        Assert.Equal("Serviço de pagamento indisponível", ErrosCartoes.Titulos.Obter("servico-pagamento-indisponivel"));
        Assert.Equal("Compra recusada pela bandeira", ErrosCartoes.Titulos.Obter("recusada-pela-bandeira"));
        Assert.Equal(("Sem cartão de crédito", "Cartão vencido"), (ErrosCartoes.Titulos.Obter("sem-cartao-credito"), ErrosCartoes.Titulos.Obter("cartao-vencido")));
        Assert.Equal(("Você não tem cartão de crédito.", "O seu cartão está vencido."), (ErrosCartoes.SemCartao.Mensagem, ErrosCartoes.CartaoVencido.Mensagem));
    }
}
