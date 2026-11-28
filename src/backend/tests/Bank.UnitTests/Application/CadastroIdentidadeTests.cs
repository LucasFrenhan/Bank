using Bank.Modulos.Identidade.Application.Usuarios;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bank.UnitTests.Application;

/// <summary>Parte de Identidade do cadastro em duas fases (specs/018-modulo-identidade, research R6).</summary>
public sealed class CadastroIdentidadeTests : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly RepositorioFalso _repositorio = new();
    private readonly MetricasCapturadas _metricas = new();
    private readonly CadastroIdentidade _cadastro;

    public CadastroIdentidadeTests() =>
        _cadastro = new CadastroIdentidade(_repositorio, new HasherFalso(), new RelogioFixo(Agora), _metricas.Metricas, NullLogger<CadastroIdentidade>.Instance);

    public void Dispose() => _metricas.Dispose();

    [Fact]
    public async Task Preparar_Valido_IncluiNaUnidadeSemGravarNemContar()
    {
        var resultado = await _cadastro.PrepararAsync(Novo(), CancellationToken.None);

        Assert.True(resultado.Sucesso);
        var preparado = resultado.Valor;
        Assert.Equal(("lucas@exemplo.com.br", "52998224725", TipoConta.PessoaFisica, Agora), (preparado.Email, preparado.Documento, preparado.TipoConta, preparado.CriadoEm));
        Assert.Equal(preparado.UsuarioId, Assert.Single(_repositorio.Pendentes).Id);
        Assert.Empty(_repositorio.Usuarios);
        Assert.Empty(_metricas.Medicoes);
    }

    [Fact]
    public async Task Preparar_Invalido_NaoIncluiNada()
    {
        var resultado = await _cadastro.PrepararAsync(new NovoUsuario(" ", "x", "1", "PF", "fraca"), CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Empty(_repositorio.Pendentes);
    }

    [Theory]
    [InlineData("ux_usuarios_email", "email-ja-cadastrado")]
    [InlineData("ux_usuarios_documento", "documento-ja-cadastrado")]
    public void ErroDeDuplicidade_RestricaoDeIdentidade_DevolveOConflito(string restricao, string codigo) =>
        Assert.Equal(codigo, _cadastro.ErroDeDuplicidade(restricao)!.Codigo);

    [Fact]
    public void ErroDeDuplicidade_RestricaoDeOutroContexto_Nulo() =>
        Assert.Null(_cadastro.ErroDeDuplicidade("ux_carteiras_usuario_id"));

    [Fact]
    public void RegistrarConcluido_ContaOCadastro()
    {
        _cadastro.RegistrarConcluido(new UsuarioPreparado(UsuarioId.Novo(Agora), "Lucas", "l@e.com", "52998224725", TipoConta.PessoaJuridica, Agora));

        var medicao = Assert.Single(_metricas.Medicoes);
        Assert.Equal(("bank.usuarios.cadastros", "PessoaJuridica"), (medicao.Nome, medicao.Tags["tipo_conta"]));
    }

    [Fact]
    public void RestricoesDoMapeamento_SaoAsInterpretadas() =>
        Assert.Equal(
            (CadastroIdentidade.IndiceEmail, CadastroIdentidade.IndiceDocumento),
            (Bank.Modulos.Identidade.Infrastructure.Persistencia.Configuracoes.UsuarioConfiguracao.IndiceEmail,
             Bank.Modulos.Identidade.Infrastructure.Persistencia.Configuracoes.UsuarioConfiguracao.IndiceDocumento));

    private static NovoUsuario Novo() => new("Lucas Silva", "Lucas@Exemplo.com.br", "529.982.247-25", "PessoaFisica", "SenhaForte@123");
}
