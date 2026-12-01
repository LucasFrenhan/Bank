namespace Bandeira.Api.Domain.Comum;

/// <summary>Categoria do erro; os endpoints traduzem em status HTTP.</summary>
internal enum TipoErro
{
    Validacao,
    NaoEncontrado,
    Conflito,
    RegraDeNegocio,
}

/// <summary>
/// Erro com um código estável, o sufixo de <c>urn:bandeira:problema:</c> (contracts/bandeira-api.md).
/// <see cref="Campos"/> só existe na validação.
/// </summary>
internal sealed record Erro(TipoErro Tipo, string Codigo, string Titulo, string Detalhe, IReadOnlyDictionary<string, string[]>? Campos = null)
{
    public static Erro Validacao(IReadOnlyDictionary<string, string[]> campos) =>
        new(TipoErro.Validacao, "validacao", "Requisição inválida", "Um ou mais campos são inválidos.", campos);
}

/// <summary>Resultado de uma operação: valor ou <see cref="Erro"/>.</summary>
internal readonly record struct Resultado<T>
{
    private Resultado(T? valor, Erro? erro)
    {
        Valor = valor;
        Erro = erro;
    }

    public T? Valor { get; }

    public Erro? Erro { get; }

    public bool Sucesso => Erro is null;

#pragma warning disable CA2225 // conversões implícitas são a forma de construir o resultado
    public static implicit operator Resultado<T>(T valor) => new(valor, null);

    public static implicit operator Resultado<T>(Erro erro) => new(default, erro);
#pragma warning restore CA2225
}
