using Bank.Modulos.Identidade.Application.Usuarios;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.SharedKernel;

namespace Bank.UnitTests.Application;

/// <summary>Caso de uso de consulta dos dados do titular (specs/005-usuarios-me).</summary>
public class ObterTitularTests
{
    private static readonly TitularIdentidade Titular = new(
        UsuarioId.De(Guid.CreateVersion7()),
        "Empresa Exemplo Ltda",
        "contato@exemplo.com.br",
        "12ABC34501DE35",
        TipoConta.PessoaJuridica,
        new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Executar_UsuarioExistente_DevolveOsDadosDaConsulta()
    {
        var casoDeUso = new ObterTitular(new ConsultasFalsas(Titular));

        var resultado = await casoDeUso.ExecutarAsync(Titular.UsuarioId, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(Titular, resultado.Valor);
    }

    [Fact]
    public async Task Executar_UsuarioInexistente_UsuarioNaoEncontrado()
    {
        var casoDeUso = new ObterTitular(new ConsultasFalsas(Titular));

        var resultado = await casoDeUso.ExecutarAsync(UsuarioId.De(Guid.CreateVersion7()), CancellationToken.None);

        Assert.Equal(ErrosUsuario.NaoEncontrado, Assert.Single(resultado.Erros));
    }

    private sealed class ConsultasFalsas(TitularIdentidade titular) : IConsultasIdentidade
    {
        public Task<TitularIdentidade?> ObterTitularAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
            Task.FromResult(titular.UsuarioId == usuarioId ? titular : null);

        public Task<IReadOnlyDictionary<UsuarioId, TitularIdentidade>> ObterTitularesAsync(IReadOnlyCollection<UsuarioId> usuarios, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<UsuarioEncontrado?> ObterPorDocumentoAsync(string documento, CancellationToken cancellationToken) =>
            Task.FromResult<UsuarioEncontrado?>(null);

        public Resultado<string> NormalizarDocumento(string? documento, string campo) => throw new NotSupportedException();

        public string OcultarDocumento(string documento) => throw new NotSupportedException();
    }
}
