namespace Bank.SharedKernel.Aplicacao;

/// <summary>
/// Uma entrega de mensagem, sem tipos do broker (specs/023-modulo-notificacoes, research R3;
/// contracts/entrada-de-eventos.md): tipo da mensagem, id da mensagem, versão lida do cabeçalho (se houver) e corpo.
/// </summary>
public sealed record MensagemDeEvento(string? Tipo, string? IdDaMensagem, int? VersaoNoCabecalho, ReadOnlyMemory<byte> Corpo);

/// <summary>
/// Resultado da leitura de uma <see cref="MensagemDeEvento"/>: válida (identificador do evento e conteúdo, opaco para a
/// mensageria) ou inválida (motivo e, se já conhecido, o identificador do evento).
/// </summary>
public sealed record LeituraDeEvento
{
    private LeituraDeEvento(Guid? eventoId, object? conteudo, string? erro)
    {
        EventoId = eventoId;
        Conteudo = conteudo;
        Erro = erro;
    }

    public Guid? EventoId { get; }

    /// <summary>Conteúdo lido, interpretado só pelo manipulador que o produziu; nulo quando inválida.</summary>
    public object? Conteudo { get; }

    /// <summary>Motivo da invalidade; nulo quando válida.</summary>
    public string? Erro { get; }

    public bool Valida => Conteudo is not null;

    public static LeituraDeEvento Ok(Guid eventoId, object conteudo)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        return new LeituraDeEvento(eventoId, conteudo, null);
    }

    public static LeituraDeEvento Invalida(string erro, Guid? eventoId = null) => new(eventoId, null, erro);
}

/// <summary>
/// Entrada de eventos de integração (constituição, Princípio VIII; specs/023-modulo-notificacoes, research R3 a R5),
/// par de <see cref="ISaidaDeEventos"/>. Abstração técnica, sem regra de contexto: não conhece fila, broker, tipo de
/// evento nem formato de payload. O módulo registra cada manipulador como serviço keyed scoped, com a chave igual ao
/// nome do consumidor.
/// </summary>
/// <remarks>
/// Garantias da mensageria para cada entrega: o manipulador é resolvido de um escopo próprio; <see cref="Ler"/> vem
/// primeiro e, se a leitura for inválida, a mensagem vai para a DLQ sem nova tentativa; se for válida, a mensageria
/// abre a <see cref="IUnidadeDeTrabalho"/>, registra o evento como processado, chama <see cref="ProcessarAsync"/> e
/// confirma, tudo antes do ACK. Um evento já processado é descartado sem chamar <see cref="ProcessarAsync"/>.
/// </remarks>
public interface IManipuladorDeEventos
{
    /// <summary>Tipo do evento nas métricas de consumo (ex.: <c>transferencia.concluida</c>).</summary>
    string TipoEvento { get; }

    /// <summary>Lê a entrega, sem efeitos colaterais. Inválida = DLQ sem nova tentativa, com o motivo.</summary>
    LeituraDeEvento Ler(MensagemDeEvento mensagem);

    /// <summary>
    /// Efeito do consumo. Chamado só com leitura válida, depois do registro do evento processado e antes do commit, na
    /// unidade de trabalho do escopo. Uma exceção desfaz tudo e leva à nova tentativa ou à DLQ.
    /// </summary>
    Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken);
}

/// <summary>
/// Fila consumida por um manipulador, declarada pelo módulo dono (specs/024-remover-nucleo-antigo, research R4;
/// contracts/assinatura-de-eventos.md). A mensageria deriva dela a DLQ, a routing key da DLQ e as filas de espera, e não
/// conhece nenhum nome de módulo.
/// </summary>
/// <param name="NomeConsumidor">Chave do <see cref="IManipuladorDeEventos"/> e valor de <c>eventos_processados.nome_consumidor</c>.</param>
/// <param name="Fila">Fila principal; termina em <c>.fila</c>, para os nomes derivados.</param>
/// <param name="RoutingKey">Routing key ligada à exchange de eventos.</param>
/// <param name="ComFilasEspera">Se a nova tentativa passa pelas filas de espera.</param>
public sealed record AssinaturaDeEventos(string NomeConsumidor, string Fila, string RoutingKey, bool ComFilasEspera)
{
    /// <summary>Sufixo obrigatório da fila principal.</summary>
    public const string SufixoFila = ".fila";

    public string NomeConsumidor { get; init; } = Obrigatorio(NomeConsumidor, nameof(NomeConsumidor));

    public string Fila { get; init; } = ValidarFila(Fila);

    public string RoutingKey { get; init; } = Obrigatorio(RoutingKey, nameof(RoutingKey));

    /// <summary>
    /// Intervalos de nova tentativa só desta fila, no lugar do padrão da mensageria (specs/025-bandeira-externa, R7): para
    /// consumidores que esperam uma dependência fora do processo voltar. Nulo = o padrão. Quando informado, não vazio,
    /// positivos e crescentes (repetições permitidas: a mesma fila de espera é reaproveitada).
    /// </summary>
    public IReadOnlyList<int>? IntervalosNovaTentativaMs
    {
        get => _intervalosNovaTentativaMs;
        init => _intervalosNovaTentativaMs = ValidarIntervalos(value);
    }

    private readonly IReadOnlyList<int>? _intervalosNovaTentativaMs;

    private static IReadOnlyList<int>? ValidarIntervalos(IReadOnlyList<int>? intervalos)
    {
        if (intervalos is null)
        {
            return null;
        }

        if (intervalos.Count == 0 || intervalos[0] <= 0 || intervalos.Zip(intervalos.Skip(1)).Any(par => par.Second < par.First))
        {
            throw new ArgumentException("Os intervalos de nova tentativa precisam ser positivos e crescentes.", nameof(intervalos));
        }

        return [.. intervalos];
    }

    private static string Obrigatorio(string valor, string nome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valor, nome);
        return valor;
    }

    private static string ValidarFila(string fila)
    {
        Obrigatorio(fila, nameof(Fila));
        if (!fila.EndsWith(SufixoFila, StringComparison.Ordinal))
        {
            throw new ArgumentException($"A fila '{fila}' precisa terminar em '{SufixoFila}'.", nameof(fila));
        }

        return fila;
    }
}
