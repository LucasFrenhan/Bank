using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;

namespace Bank.UnitTests.Domain.Contas;

/// <summary>
/// Débito e crédito da carteira (spec 006: RN-05; FR-015), no módulo Contas desde a specs/019-modulo-contas. As asserções
/// vieram de TransferenciaTests, que deixou de mexer em saldo (unidade dividida, FR-025).
/// </summary>
public class CarteiraTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 17, 18, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Debitar_ComSaldoSuficiente_SubtraiEAtualiza_InclusiveAteZero()
    {
        var carteira = NovaCarteira(10m);

        Assert.True(carteira.Debitar(10m, Agora.AddMinutes(1)).Sucesso);

        Assert.Equal(0m, carteira.Saldo);
        Assert.Equal(Agora.AddMinutes(1), carteira.AtualizadoEm);
    }

    [Fact]
    public void Debitar_SemSaldo_RecusaSemAlterar()
    {
        var carteira = NovaCarteira(10m);

        var resultado = carteira.Debitar(10.01m, Agora.AddMinutes(1));

        Assert.Equal(ErrosContas.SaldoInsuficiente, Assert.Single(resultado.Erros));
        Assert.Equal(10m, carteira.Saldo);
        Assert.Equal(Agora, carteira.AtualizadoEm);
    }

    [Fact]
    public void Creditar_SomaEAtualiza()
    {
        var carteira = NovaCarteira(0m);

        carteira.Creditar(4.5m, Agora.AddMinutes(1));

        Assert.Equal("4.50", carteira.Saldo.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(Agora.AddMinutes(1), carteira.AtualizadoEm);
    }

    private static Carteira NovaCarteira(decimal saldo) =>
        UsuarioComCarteira.Criar("Titular", Email.Criar($"{Guid.NewGuid():N}@exemplo.com.br").Valor, Documento.Criar("52998224725", TipoConta.PessoaFisica).Valor, "hash", ContasDeTeste.Corrente(), saldo, Agora).Carteira;
}
