namespace Bank.SharedKernel.Aplicacao;

/// <summary>
/// Transação única compartilhada pelos contextos de dados de um caso de uso (constituição, Princípio VIII:
/// unidade de trabalho no Shared Kernel; specs/018-modulo-identidade, research R1 e
/// contracts/unidade-de-trabalho.md). Não conhece nenhum contexto: uma duplicidade volta com o nome da
/// restrição violada, e quem a interpreta é o contexto dono dela.
/// </summary>
public interface IUnidadeDeTrabalho
{
    /// <summary>
    /// Abre a transação <c>ReadCommitted</c> compartilhada pelos contextos de dados do escopo.
    /// <see cref="InvalidOperationException"/> se já houver uma em andamento.
    /// </summary>
    Task IniciarAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Grava as mudanças de todos os contextos participantes, na ordem de registro, e confirma. Numa violação
    /// de unicidade, desfaz tudo e devolve <see cref="Confirmacao.Duplicidade"/> com o nome da restrição.
    /// <see cref="InvalidOperationException"/> se não houver transação.
    /// </summary>
    Task<Confirmacao> ConfirmarAsync(CancellationToken cancellationToken);

    /// <summary>Desfaz a transação em andamento (sem efeito se não houver) e descarta as mudanças rastreadas.</summary>
    Task DesfazerAsync(CancellationToken cancellationToken);
}

/// <summary>Resultado de <see cref="IUnidadeDeTrabalho.ConfirmarAsync"/>: sucesso ou a restrição única violada.</summary>
public readonly record struct Confirmacao
{
    private Confirmacao(string? restricao) => Restricao = restricao;

    /// <summary>Nome da restrição única violada; <c>null</c> quando a confirmação deu certo.</summary>
    public string? Restricao { get; }

    public bool Sucesso => Restricao is null;

    public static Confirmacao Ok => default;

    public static Confirmacao Duplicidade(string restricao)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(restricao);
        return new Confirmacao(restricao);
    }
}
