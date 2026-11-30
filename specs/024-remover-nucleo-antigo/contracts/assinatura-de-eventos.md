# Contrato técnico: assinatura de eventos (Shared Kernel)

**Feature**: [../spec.md](../spec.md) · FR-006, FR-006a, FR-009 · research R4

Complementa a entrada de eventos da spec 023
([../../023-modulo-notificacoes/contracts/entrada-de-eventos.md](../../023-modulo-notificacoes/contracts/entrada-de-eventos.md)),
que não muda. Com ela, o módulo declara a fila que consome e o bloco de mensageria deixa de
conhecer nomes de módulos.

## Tipo (kernel puro)

Arquivo `src/backend/src/SharedKernel/Bank.SharedKernel/Aplicacao/EntradaDeEventos.cs`.

```csharp
namespace Bank.SharedKernel.Aplicacao;

/// Fila consumida por um manipulador: nome do consumidor (chave do manipulador e valor de
/// eventos_processados.nome_consumidor), fila principal, routing key ligada à exchange de eventos e uso de
/// filas de espera para nova tentativa.
public sealed record AssinaturaDeEventos(string NomeConsumidor, string Fila, string RoutingKey, bool ComFilasEspera);
```

Validação no construtor: os quatro campos são obrigatórios, e a fila termina em `.fila`. É a
regra que permite derivar os nomes abaixo.

## Registro (infraestrutura comum)

Arquivo `src/backend/src/SharedKernel/Bank.SharedKernel.Infrastructure/Mensageria/EntradaDeEventosRegistro.cs`.

```csharp
namespace Bank.SharedKernel.Infrastructure.Mensageria;

public static class EntradaDeEventosRegistro
{
    /// Registra TManipulador como IManipuladorDeEventos keyed scoped (chave = NomeConsumidor) e a assinatura
    /// como singleton. Única forma de um módulo inscrever um consumidor.
    public static IServiceCollection AddEntradaDeEventos<TManipulador>(this IServiceCollection servicos, AssinaturaDeEventos assinatura)
        where TManipulador : class, IManipuladorDeEventos;
}
```

## Uso em Notificações

```csharp
// Infrastructure/Mensageria/AssinaturasNotificacoes.cs (internal)
internal static class AssinaturasNotificacoes
{
    public static readonly AssinaturaDeEventos Transferencias = new(
        NomesConsumidores.Transferencias, "notificacoes.transferencias.fila", "transferencia.concluida", ComFilasEspera: true);

    public static readonly AssinaturaDeEventos Cobrancas = new(
        NomesConsumidores.Cobrancas, "notificacoes.cobrancas.fila", "cobranca.paga", ComFilasEspera: true);
}

// ModuloNotificacoes.AddModuloNotificacoesWorker
servicos.AddEntradaDeEventos<ManipuladorTransferenciaConcluida>(AssinaturasNotificacoes.Transferencias);
servicos.AddEntradaDeEventos<ManipuladorCobrancaPaga>(AssinaturasNotificacoes.Cobrancas);
```

## O que a mensageria deriva (nomes iguais aos de hoje)

| Nome | Regra | `Transferencias` | `Cobrancas` |
| --- | --- | --- | --- |
| Fila principal | `Fila` | `notificacoes.transferencias.fila` | `notificacoes.cobrancas.fila` |
| Binding | `banco.eventos.topic` + `RoutingKey` | `transferencia.concluida` | `cobranca.paga` |
| Argumentos da principal | DLX `banco.eventos.dlx`, routing key `RoutingKey.dlq` | `transferencia.concluida.dlq` | `cobranca.paga.dlq` |
| DLQ | raiz + `.dlq` | `notificacoes.transferencias.dlq` | `notificacoes.cobrancas.dlq` |
| Binding da DLQ | `banco.eventos.dlx` + `RoutingKey.dlq` | `transferencia.concluida.dlq` | `cobranca.paga.dlq` |
| Filas de espera | raiz + `.espera.<ms>`, TTL `<ms>`, DLX padrão → `Fila` | `notificacoes.transferencias.espera.<ms>` | `notificacoes.cobrancas.espera.<ms>` |

Raiz = `Fila` sem o sufixo `.fila`. Exchanges, durabilidade e argumentos não mudam
(spec 010, `contracts/topologia-e-mensagens.md`).

## Garantias na partida do Worker

`ConsumidoresDeEventos.StartAsync` falha, com mensagem que nomeia o consumidor, quando:

- uma assinatura não tem `IManipuladorDeEventos` keyed com o mesmo `NomeConsumidor`;
- um `IManipuladorDeEventos` keyed não tem assinatura;
- dois registros repetem `NomeConsumidor` ou `Fila`.

Sem assinatura nenhuma, o Worker parte (só o despachante), mas `/health/pronto` continua
dependendo de haver consumidores inscritos, como hoje (`EstadoMensageria.Pronto` exige ao menos
um).
