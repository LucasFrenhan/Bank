namespace Bank.SharedKernel;

/// <summary>Natureza de uma falha esperada; define o status HTTP na camada de transporte.</summary>
public enum TipoErro
{
    Validacao,
    Conflito,
    NaoAutorizado,
    NaoEncontrado,

    /// <summary>Regra de negócio violada com dados válidos (422).</summary>
    RegraDeNegocio,

    /// <summary>
    /// Dependência fora do processo sem resposta válida (503, com <c>Retry-After</c>): o cliente pode repetir com a mesma
    /// chave (specs/025-bandeira-externa, R9).
    /// </summary>
    Indisponivel,
}

/// <summary>
/// Falha esperada de uma regra de negócio. <see cref="Codigo"/> é estável e documentado no
/// contrato (constituição, Princípio III); <see cref="Campo"/> identifica o campo inválido em
/// erros de validação; <see cref="Detalhes"/> carrega dados estruturados, publicados como extensões
/// do <c>ProblemDetails</c> (specs/009-limite-transferencia, research R5).
/// </summary>
public sealed record Erro(
    string Codigo,
    string Mensagem,
    TipoErro Tipo,
    string? Campo = null,
    IReadOnlyDictionary<string, object?>? Detalhes = null)
{
    public const string CodigoValidacao = "validacao";

    public static Erro Validacao(string campo, string mensagem) =>
        new(CodigoValidacao, mensagem, TipoErro.Validacao, campo);

    /// <summary>Falha de uma dependência externa (503).</summary>
    public static Erro Indisponivel(string codigo, string mensagem) => new(codigo, mensagem, TipoErro.Indisponivel);
}
