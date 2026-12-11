using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>Estorno de uma compra, como Cartões o expõe (specs/027-pagamento-parcial-estorno, contracts/contratos-publicos.md).</summary>
public readonly record struct EstornoRef(Guid Valor) : IIdentificador<EstornoRef>
{
    public static EstornoRef De(Guid valor) => new(valor);

    /// <summary>Novo identificador UUIDv7, ordenado pelo instante de criação.</summary>
    public static EstornoRef Novo(DateTimeOffset agora) => new(Guid.CreateVersion7(agora));

    public override string ToString() => Valor.ToString();
}

/// <summary>Estado do estorno.</summary>
public enum EstadoEstorno
{
    AguardandoBandeira = 1,
    Aprovado,
    Recusado,
    Expirado,
}

/// <summary>Quem iniciou o estorno.</summary>
public enum OrigemEstorno
{
    Cobrador = 1,
    Bandeira,
}

/// <summary>O estorno mais recente de uma cobrança paga com cartão.</summary>
/// <param name="Motivo">Só na recusa.</param>
public sealed record EstornoDaCobranca(
    EstornoRef Id,
    ReferenciaCobranca Cobranca,
    EstadoEstorno Estado,
    OrigemEstorno Origem,
    string? Motivo,
    DateTimeOffset SolicitadoEm,
    DateTimeOffset? DecididoEm);

/// <summary>Resultado do pedido: o estorno e se ele já existia com a mesma chave.</summary>
public sealed record EstornoSolicitado(EstornoDaCobranca Estorno, bool Repetido);

/// <summary>
/// Estorno da compra paga com cartão, usado por Cobranças (specs/027-pagamento-parcial-estorno, FR-009 a FR-014; research
/// R5). A ordem dos bloqueios é cobrança → recebível → cartão → carteira.
/// </summary>
public interface IEstornosCartoes
{
    /// <summary>
    /// Na unidade de trabalho de quem chama, com a cobrança e o recebível já bloqueados. Bloqueia o cartão e acrescenta o
    /// estorno e o evento <c>cartoes.estorno-solicitado</c>. Erros: <see cref="ErrosCartoes.EstornoJaExistente"/>,
    /// <see cref="ErrosCartoes.PrazoEstornoEncerrado"/> e <see cref="ErrosCartoes.CobrancaNaoEstornavel"/>. Mesma chave:
    /// devolve o estorno original, com <see cref="EstornoSolicitado.Repetido"/>. Sem transação, lança
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    Task<Resultado<EstornoSolicitado>> SolicitarAsync(ReferenciaCobranca cobranca, Guid chaveIdempotencia, CancellationToken cancellationToken);

    /// <summary>O estorno mais recente de cada cobrança que tiver um. Só leitura.</summary>
    Task<IReadOnlyDictionary<ReferenciaCobranca, EstornoDaCobranca>> ObterAsync(
        IReadOnlyCollection<ReferenciaCobranca> cobrancas, CancellationToken cancellationToken);

    /// <summary>Nulo se o estorno estiver disponível; senão, o erro que <see cref="SolicitarAsync"/> daria. Só leitura.</summary>
    Task<Erro?> VerificarAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken);
}

/// <summary>Decisão sobre um estorno, entregue a Cobranças.</summary>
/// <param name="Tardia">Aprovação de um estorno já expirado (o débito já foi devolvido).</param>
public sealed record DecisaoEstorno(
    EstornoRef Estorno,
    ReferenciaCobranca Cobranca,
    OrigemEstorno Origem,
    EstadoEstorno Estado,
    bool Tardia,
    DateTimeOffset Em);

/// <summary>
/// Efeito da decisão do estorno no cobrador. Declarada por Cartões e implementada por Cobranças, na mesma transação da
/// decisão (specs/027-pagamento-parcial-estorno, research R5).
/// </summary>
public interface IReacaoEstorno
{
    /// <summary>Bloqueia a cobrança e o recebível. Chamada ANTES de bloquear o cartão.</summary>
    Task PrepararAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken);

    /// <summary>Ajusta recebível, carteira e dívida. Chamada DEPOIS de aplicar nas faturas.</summary>
    Task ConcluirAsync(DecisaoEstorno decisao, CancellationToken cancellationToken);
}
