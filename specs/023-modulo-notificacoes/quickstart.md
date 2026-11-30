# Quickstart: validação do módulo Notificações

**Feature**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Comandos a partir de `src/backend`, salvo indicação. Pré-requisitos: .NET 10 SDK, Docker (Testcontainers
e Compose) e Node para o e2e.

## 1. Build e suíte

```powershell
dotnet build Bank.slnx -warnaserror
dotnet test Bank.slnx
```

Esperado: tudo verde, sem asserção de comportamento alterada (SC-001). Em destaque:
`ConsumoIdempotenteTests`, `NovaTentativaEDlqTests`, `NotificacoesAuditoriaTests`,
`NotificacoesCobrancaTests`, `TopologiaTests`, `BrokerIndisponivelTests`, `RastreamentoMensageriaTests`,
`DadosSensiveisMensageriaTests`, `EventoPendenteOutboxTests`, os testes dos leitores,
`MensagemRabbitMqTests`, `ManipuladoresDeEventosTests`, `MigracaoNotificacoesTests` e os testes de
arquitetura.

## 2. Fronteiras

```powershell
dotnet test tests/Bank.ArchitectureTests
```

Esperado: `ExcecoesConhecidas` vazia; o núcleo antigo e os hosts só citam `ModuloNotificacoes`; o
módulo só cita contratos de Identidade, Transferências e Cobranças e o Shared Kernel (SC-003).
Conferência rápida:

```powershell
git grep -n "Bank.Domain.Notificacoes\|Bank.Application.Notificacoes\|INotificador\|INotificacoesAuditoria\|MetricasNotificacoes" -- src/Bank.Domain src/Bank.Application src/Bank.Infrastructure src/Bank.Api src/Bank.Worker
git grep -n "notificacoes_auditoria" -- src ':!src/Bank.Infrastructure/Persistencia/Migrations' ':!src/Modulos/Notificacoes'
```

Esperado: nenhuma ocorrência (SC-004). `src/Bank.Domain` só tem o `DomainAssemblyMarker`.

## 3. Modelo sem mudança pendente

```powershell
dotnet ef migrations has-pending-model-changes -p src/Bank.Infrastructure -s src/Bank.Api -c BankDbContext
dotnet ef migrations has-pending-model-changes -p src/Modulos/Notificacoes/Bank.Modulos.Notificacoes -s src/Bank.Api -c NotificacoesDbContext
```

Repetir para `IdentidadeDbContext`, `ContasDbContext`, `TransferenciasDbContext`, `CartoesDbContext` e
`CobrancasDbContext`.

## 4. Migração num banco populado

Coberto por `MigracaoNotificacoesTests`. Manualmente, com o Compose numa base da `main`:

1. Subir a `main` (API e Worker), fazer uma transferência e pagar uma cobrança; esperar as 4
   notificações.
2. Trocar para a branch e subir a API (aplica as migrations).
3. Conferir:

```sql
SELECT table_schema, count(*) FROM information_schema.tables WHERE table_name = 'notificacoes_auditoria' GROUP BY 1;
-- esperado: só notificacoes
SELECT count(*) FROM notificacoes.notificacoes_auditoria;
-- esperado: o mesmo total de antes
SELECT conname FROM pg_constraint WHERE contype = 'f'
  AND (conrelid::regclass::text LIKE 'notificacoes.%' OR confrelid::regclass::text LIKE 'notificacoes.%');
-- esperado: nenhuma linha
SELECT indexname FROM pg_indexes WHERE schemaname = 'notificacoes';
-- esperado: pk_notificacoes_auditoria, ux_notificacoes_auditoria_evento_tipo, ix_notificacoes_auditoria_usuario_destino_id
```

4. Republicar um evento já processado antes da migração (pela UI de gerenciamento do RabbitMQ, mesmo
   `message_id`): descartado como duplicado, sem notificação nova (SC-006).

## 5. Worker

Subir o Worker com o Compose e:

- conferir no RabbitMQ os consumidores `notificacoes-transferencias` e `notificacoes-cobrancas`, as
  filas, as filas de espera e as DLQs iguais às da `main` (SC-002);
- fazer uma transferência e pagar uma cobrança: duas notificações por evento, com o mesmo texto de antes;
  logs 5100 e 5110 com os mesmos campos; métrica `bank.notificacoes.enviadas` por `papel`;
- publicar na fila uma mensagem com `type` errado: vai para a DLQ sem nova tentativa, com o mesmo
  motivo.

## 6. e2e

```powershell
cd ../frontend; npx playwright test
```

Esperado: tudo verde sem mudança (o frontend não usa notificações).

## 7. Fechamento

- Comentário na #67 com schema, tabela movida, linha de base, histórico próprio, o que sobrou no
  `BankDbContext` (outbox e eventos processados) e que `Bank.Domain` ficou vazio, para ser removido na
  #67 (FR-018, SC-007).
- Checkboxes da #61 marcados conforme o executado.
