# Contrato público: `Bank.Modulos.Notificacoes.Contratos`

**Feature**: [../spec.md](../spec.md) · FR-002, FR-010 · research R7, R10

Só a BCL e `Bank.SharedKernel` (MOD-04). Tudo o mais do módulo é `internal`, exceto
`ModuloNotificacoes`.

## Conteúdo

```csharp
namespace Bank.Modulos.Notificacoes.Contratos;

/// Marcador do assembly de contratos (specs/017-modulos-fundacao). Sem tipos de negócio até a #71.
public static class ContratosNotificacoesAssemblyMarker;
```

Nenhum tipo de negócio: nenhum outro contexto usa tipos de Notificações hoje. A #71 (notificações para
clientes) acrescenta aqui o que tiver consumidor real, por exemplo uma consulta das notificações de um
titular para a API.

## `ModuloNotificacoes` (ponto de registro, fora do contrato)

| Membro | Uso |
| --- | --- |
| `AddModuloNotificacoes(servicos, configuracao)` | API e Worker: banco compartilhado, `NotificacoesDbContext` (histórico em `notificacoes`), repositório |
| `AddModuloNotificacoesApi(...)` | só `MigracoesNotificacoesNaInicializacao`; sem endpoints |
| `AddModuloNotificacoesWorker(...)` | métricas, os dois casos de uso e os manipuladores keyed `notificacoes-transferencias` e `notificacoes-cobrancas` |
| `NomeMedidor` | `"Bank.Notificacoes"` (instrumento `bank.notificacoes.enviadas`, dimensão `papel`) |

Não há `MapModuloNotificacoes`: o módulo não expõe rotas (FR-002).

## Contratos de outros módulos usados por Notificações

| Módulo | Tipos |
| --- | --- |
| Identidade | `UsuarioId`, `IConsultasIdentidade.ObterTitularesAsync` (verificação de destinatários, FR-009) |
| Transferências | `TransferenciaConcluidaV1` (`Tipo`, `VersaoAtual`, `Json`), `TransferenciaId` |
| Cobranças | `CobrancaPagaV1` (`Tipo`, `VersaoAtual`, `Json`), `CobrancaId` |

Os formatos dos eventos não mudam (FR-012).

## O que não está no contrato

`NotificacaoAuditoria`, `NotificacaoAuditoriaId`, `TipoNotificacao`, `CanalNotificacao`, casos de uso,
abstrações, leitores, manipuladores, `NotificacoesDbContext` e mapeamento.
