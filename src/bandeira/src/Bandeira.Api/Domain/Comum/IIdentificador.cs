namespace Bandeira.Api.Domain.Comum;

/// <summary>
/// Identificador tipado sobre um <see cref="Guid"/> (constituição, Restrições: identificadores tipados).
/// Abstração própria da bandeira: ela não referencia nada do Bank (specs/025-bandeira-externa, RN-01).
/// Nas fronteiras (HTTP, SQL) todos viram UUID.
/// </summary>
internal interface IIdentificador<TSelf>
    where TSelf : struct, IIdentificador<TSelf>
{
    Guid Valor { get; }

    /// <summary>Embrulha um valor já existente (banco, rota, corpo).</summary>
    static abstract TSelf De(Guid valor);
}
