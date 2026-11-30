using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Notificacoes.Infrastructure.Mensageria;

/// <summary>
/// Base dos manipuladores de eventos de Notificações (specs/023-modulo-notificacoes, research R6): converte a
/// <see cref="LeituraMensagem{T}"/> do leitor em <see cref="LeituraDeEvento"/>, com o mesmo motivo e o mesmo
/// identificador, e faz o cast do conteúdo para <typeparamref name="T"/> num só lugar.
/// </summary>
internal abstract class ManipuladorDeEvento<T> : IManipuladorDeEventos
    where T : class
{
    public abstract string TipoEvento { get; }

    public LeituraDeEvento Ler(MensagemDeEvento mensagem)
    {
        var leitura = LerConteudo(mensagem);
        return leitura.Valida
            ? LeituraDeEvento.Ok(leitura.EventoId!.Value, leitura.Conteudo!)
            : LeituraDeEvento.Invalida(leitura.Erro!, leitura.EventoId);
    }

    public Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(leitura);

        return leitura.Conteudo is T conteudo
            ? ProcessarAsync(conteudo, cancellationToken)
            : throw new ArgumentException($"A leitura não traz um {typeof(T).Name}.", nameof(leitura));
    }

    /// <summary>Leitura tipada da entrega, sem efeitos colaterais.</summary>
    protected abstract LeituraMensagem<T> LerConteudo(MensagemDeEvento mensagem);

    /// <summary>Efeito do consumo sobre o conteúdo já lido.</summary>
    protected abstract Task ProcessarAsync(T conteudo, CancellationToken cancellationToken);
}
