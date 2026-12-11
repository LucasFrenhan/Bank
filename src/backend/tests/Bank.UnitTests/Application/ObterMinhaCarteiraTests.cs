using Bank.Modulos.Contas.Application.Carteiras;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;

namespace Bank.UnitTests.Application;

/// <summary>
/// Carteira do titular (spec 003, US3), no módulo Contas desde a specs/019-modulo-contas (research R10): os dados de Contas
/// e o titular de Identidade chegam pelos dois contratos; os dublês mudaram, as asserções são as de antes.
/// </summary>
public class ObterMinhaCarteiraTests
{
    private static readonly UsuarioId UsuarioId = UsuarioId.De(Guid.CreateVersion7());

    [Fact]
    public async Task Executar_UsuarioExistente_DevolveCarteiraComEscala2()
    {
        var carteira = new CarteiraDoUsuario(CarteiraId.De(Guid.CreateVersion7()), UsuarioId, 10m, "BRL", DateTimeOffset.UtcNow, new DadosContaBancaria("001", "One Bank", "0001", "00000001", "6", TipoContaBancaria.ContaCorrente));
        var casoDeUso = new ObterMinhaCarteira(new ContasFalsas(carteira), new TitularFalso(UsuarioId));

        var resultado = await casoDeUso.ExecutarAsync(UsuarioId, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(UsuarioId, resultado.Valor.UsuarioId);
        Assert.Equal("10.00", resultado.Valor.Saldo.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(0, "0.00")]
    [InlineData(146, "146.00")]
    public async Task Executar_DividaEmAberto_VemDeContas_ComEscala2(decimal divida, string esperado)
    {
        var carteira = new CarteiraDoUsuario(CarteiraId.De(Guid.CreateVersion7()), UsuarioId, 0m, "BRL", DateTimeOffset.UtcNow,
            new DadosContaBancaria("001", "One Bank", "0001", "00000001", "6", TipoContaBancaria.ContaCorrente), divida);
        var casoDeUso = new ObterMinhaCarteira(new ContasFalsas(carteira), new TitularFalso(UsuarioId));

        var resultado = await casoDeUso.ExecutarAsync(UsuarioId, CancellationToken.None);

        Assert.Equal(esperado, resultado.Valor.DividaEmAberto.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Executar_UsuarioInexistente_CarteiraNaoEncontrada()
    {
        var casoDeUso = new ObterMinhaCarteira(new ContasFalsas(null), new TitularFalso(UsuarioId));

        var resultado = await casoDeUso.ExecutarAsync(UsuarioId, CancellationToken.None);

        Assert.Equal(ErrosContas.CarteiraNaoEncontrada, Assert.Single(resultado.Erros));
    }

    private sealed class ContasFalsas(CarteiraDoUsuario? carteira) : IConsultasContas
    {
        public Task<CarteiraDoUsuario?> ObterCarteiraDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
            Task.FromResult(carteira?.UsuarioId == usuarioId ? carteira : null);

        public Task<IReadOnlyDictionary<CarteiraId, UsuarioId>> ObterUsuariosDasCarteirasAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PaginaRazao> ObterRazaoAsync(CarteiraId carteiraId, DirecaoLancamento? direcao, int deslocamento, int quantidade, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class TitularFalso(UsuarioId existente) : IConsultasIdentidade
    {
        public Task<TitularIdentidade?> ObterTitularAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
            Task.FromResult(usuarioId == existente
                ? new TitularIdentidade(usuarioId, "Lucas", "lucas@exemplo.com.br", "52998224725", TipoConta.PessoaFisica, DateTimeOffset.UtcNow)
                : null);

        public Task<IReadOnlyDictionary<UsuarioId, TitularIdentidade>> ObterTitularesAsync(IReadOnlyCollection<UsuarioId> usuarios, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<UsuarioEncontrado?> ObterPorDocumentoAsync(string documento, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Resultado<string> NormalizarDocumento(string? documento, string campo) => throw new NotSupportedException();

        public string OcultarDocumento(string documento) => Documento.Ocultar(documento);
    }
}
