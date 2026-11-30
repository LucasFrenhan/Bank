# Contrato técnico: entrada de eventos (Shared Kernel)

**Feature**: [../spec.md](../spec.md) · FR-005 a FR-007 · research R3 a R6

Arquivo `src/backend/src/SharedKernel/Bank.SharedKernel/Aplicacao/EntradaDeEventos.cs`, par de
`SaidaDeEventos.cs`. Abstração técnica, sem regra de contexto: não conhece fila, broker, tipo de evento
nem formato de payload (Princípio VIII, justificativa no research R3).

## Tipos

```csharp
namespace Bank.SharedKernel.Aplicacao;

/// Uma entrega, sem tipos do broker: tipo da mensagem, id da mensagem, versão do cabeçalho e corpo.
public sealed record MensagemDeEvento(string? Tipo, string? IdDaMensagem, int? VersaoNoCabecalho, ReadOnlyMemory<byte> Corpo);

/// Resultado da leitura: válida (EventoId e conteúdo, opaco para a mensageria) ou inválida (motivo).
public sealed record LeituraDeEvento
{
    public Guid? EventoId { get; }
    public object? Conteudo { get; }
    public string? Erro { get; }
    public bool Valida { get; }      // Conteudo não nulo

    public static LeituraDeEvento Ok(Guid eventoId, object conteudo);
    public static LeituraDeEvento Invalida(string erro, Guid? eventoId = null);
}

/// Lê e processa as mensagens de uma fila, dentro da unidade de trabalho aberta pela mensageria.
public interface IManipuladorDeEventos
{
    /// Tipo do evento nas métricas de consumo (ex.: "transferencia.concluida").
    string TipoEvento { get; }

    /// Sem efeitos colaterais. Inválida = DLQ sem nova tentativa, com o motivo.
    LeituraDeEvento Ler(MensagemDeEvento mensagem);

    /// Efeito do consumo. Chamado só com leitura válida, depois do registro do evento processado e antes do commit.
    /// Uma exceção desfaz tudo e leva à nova tentativa ou à DLQ.
    Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken);
}
```

## Registro

O módulo registra cada manipulador como serviço **keyed scoped**, com a chave igual ao nome do
consumidor (`eventos_processados.nome_consumidor`):

```csharp
servicos.AddKeyedScoped<IManipuladorDeEventos, ManipuladorTransferenciaConcluida>("notificacoes-transferencias");
servicos.AddKeyedScoped<IManipuladorDeEventos, ManipuladorCobrancaPaga>("notificacoes-cobrancas");
```

## Garantias da mensageria técnica (núcleo antigo)

Para cada entrega na fila do consumidor `N`:

1. monta a `MensagemDeEvento` (`Type`, `MessageId`, cabeçalho `versao`, corpo) e abre um escopo;
2. resolve o manipulador keyed `N`; sem manipulador, o consumidor não parte
   (`InvalidOperationException` no `StartAsync`);
3. `Ler`; se inválida, DLQ sem nova tentativa, como hoje;
4. `IUnidadeDeTrabalho.IniciarAsync` → registra `(EventoId, N)` em `eventos_processados`. Se já
   existia, confirma e descarta como duplicado. Senão, `ProcessarAsync` → `ConfirmarAsync`;
5. ACK só depois do commit. Exceção em 4: escopo descartado sem commit, nova tentativa (fila de
   espera) ou DLQ, conforme a `PoliticaNovaTentativa`.

Topologia, nomes de filas e de consumidores, cabeçalhos, spans, métricas e logs da mensageria não
mudam.
