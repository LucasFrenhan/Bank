# Contrato: público do módulo Transferências

**Versão**: 1.0.0 · **Spec**: [../spec.md](../spec.md) · **Research**: R5, R6, R8, R9

Contrato interno do processo (constituição, Princípio V). Pode mudar sem versão nova, desde que
todos os consumidores sejam ajustados no mesmo PR. O formato da mensagem, por outro lado, é contrato
externo de mensageria e **não muda** (RN-03).

- **Projeto**: `src/backend/src/Modulos/Transferencias/Bank.Modulos.Transferencias.Contratos`.
- **Namespace**: `Bank.Modulos.Transferencias.Contratos`.
- **Depende de**: BCL (inclusive `System.Text.Json`) e `Bank.SharedKernel`.

O contrato HTTP de `/api/v1/transferencias` (realizar, destinatário, extrato, limites e consulta)
não muda. Ele continua descrito em `specs/006-transferencias`, `specs/008-consulta-transferencia` e
`specs/009-limite-transferencia`.

## Identificador

```csharp
/// Identificador de uma transferência (UUIDv7).
public readonly record struct TransferenciaId(Guid Valor) : IIdentificador<TransferenciaId>;   // De, Novo(agora), ToString
```

Usado pelo núcleo antigo na notificação (`NotificacaoTransferencia`) e no leitor da mensagem.

## Mensagem `transferencia.concluida` v1

```csharp
public sealed record TransferenciaConcluidaV1(
    Guid EventoId,
    string TipoEvento,          // sempre TipoEventoValor
    int Versao,                 // sempre VersaoAtual
    Guid TransferenciaId,
    Guid PagadorUsuarioId,
    string PagadorNome,
    Guid RecebedorUsuarioId,
    string RecebedorNome,
    decimal Valor,
    string? Descricao,
    DateTimeOffset OcorridoEm)
{
    public const string Tipo = "transferencia.concluida";   // tipo no outbox e na mensagem
    public const int VersaoAtual = 1;                        // a propriedade Versao impede o mesmo nome (como em CobrancaPagaV1)
    public const string TipoEventoValor = "TransferenciaConcluida";

    /// camelCase, UTF-8; nulos serializados como null (JsonSerializerDefaults.Web).
    public static JsonSerializerOptions Json { get; }

    public string Serializar();
}
```

- A ordem das propriedades e o JSON são os de
  `specs/010-mensageria-rabbitmq/contracts/evento-transferencia-concluida.md` (revisão de
  2026-11-21). Nenhum campo novo, removido ou renomeado.
- Quem publica: só o módulo, pela `ISaidaDeEventos`, na transação da transferência.
- Quem lê: `LeitorTransferenciaConcluida` (núcleo antigo, Notificações), que valida tipo, versão e
  campos obrigatórios como hoje.

## Ponto de registro

```csharp
public static class ModuloTransferencias
{
    public const string NomeMedidor = "Bank.Transferencias";

    public static IServiceCollection AddModuloTransferencias(this IServiceCollection servicos, IConfiguration configuracao);
    public static IServiceCollection AddModuloTransferenciasApi(this IServiceCollection servicos, IConfiguration configuracao);
    public static IServiceCollection AddModuloTransferenciasWorker(this IServiceCollection servicos, IConfiguration configuracao);
    public static IEndpointRouteBuilder MapModuloTransferencias(this IEndpointRouteBuilder rotas);
}
```

O que cada método registra está no research R9. É o único tipo público do assembly
`Bank.Modulos.Transferencias`.

## O que o módulo usa de fora

| De | Tipos |
| --- | --- |
| `Bank.Modulos.Identidade.Contratos` | `UsuarioId`, `TipoConta`, `IConsultasIdentidade`, `ErrosIdentidade`, `Permissao`, `PoliticasIdentidade` |
| `Bank.Modulos.Contas.Contratos` | `CarteiraId`, `IConsultasContas`, `IMovimentacaoContas`, `Movimentacao`, `OrigemId`, `TipoLancamento`, `DirecaoLancamento`, `TipoOrigem`, `ItemRazao`, `ErrosContas` |
| `Bank.SharedKernel` | `Resultado`, `Erro`, `EventoId`, `Dinheiro`, `ValorMonetario`, `CalendarioBrasilia`, `IUnidadeDeTrabalho`, `ISaidaDeEventos`, `ErrosIdempotencia`, `Paginacao` |
| `Bank.SharedKernel.Infrastructure` | `BancoCompartilhado`, `IdentificadorConverter`, `LeitorSqlEmbutido` |
| `Bank.SharedKernel.Web` | `ResultadoHttp`, `TitulosProblema`, `EndpointsIdempotentes` |

## Abstração de saída de eventos (Shared Kernel)

```csharp
namespace Bank.SharedKernel.Aplicacao;

public sealed record EventoDeIntegracao(EventoId Id, string Tipo, int Versao, string Payload, DateTimeOffset OcorridoEm);

/// Registra um evento para gravação no outbox na unidade de trabalho em andamento. Não grava nem publica sozinha:
/// o evento só existe se a unidade for confirmada.
public interface ISaidaDeEventos
{
    void Adicionar(EventoDeIntegracao evento);
}
```

Implementada pelo núcleo antigo (`SaidaDeEventosOutbox`) sobre `outbox_eventos`, com o contexto de
trace capturado na chamada. Justificativa no plano (Complexity Tracking e research R4).
