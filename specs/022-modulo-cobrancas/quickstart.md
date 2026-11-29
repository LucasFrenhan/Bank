# Quickstart: validação do módulo Cobranças

**Feature**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Comandos a partir de `src/backend`, salvo indicação. Pré-requisitos: .NET 10 SDK, Docker (Testcontainers
e Compose) e Node para o e2e.

## 1. Build e suíte

```powershell
dotnet build Bank.slnx -warnaserror
dotnet test Bank.slnx
```

Esperado: tudo verde, sem asserção de comportamento alterada (SC-001). Em destaque:
`PagamentoCobrancaTests`, `ConcorrenciaPagamentoTests`, `RecebiveisTests`, `ProcessamentoDiarioTests`,
`NotificacoesCobrancaTests`, `ContratoEventosTests`, `MigracaoCobrancasTests`,
`ContratoHttpCobrancasTests`, `MetricasCobrancasTests` e os testes de arquitetura.

## 2. Fronteiras

```powershell
dotnet test tests/Bank.ArchitectureTests
```

Esperado: `ExcecoesConhecidas` vazia; o núcleo antigo e os hosts só citam `Bank.Modulos.Cobrancas.Contratos`
e `ModuloCobrancas`; o módulo só cita contratos de Identidade, Contas e Cartões (SC-003, SC-004).
Conferência rápida:

```powershell
git grep -n "Bank.Domain.Cobrancas\|Bank.Domain.Recebiveis\|Bank.Application.Cobrancas\|Bank.Application.Recebiveis" -- src
```

Esperado: nenhuma ocorrência.

## 3. Modelo sem mudança pendente

```powershell
dotnet ef migrations has-pending-model-changes -p src/Bank.Infrastructure -s src/Bank.Api -c BankDbContext
dotnet ef migrations has-pending-model-changes -p src/Modulos/Cobrancas/Bank.Modulos.Cobrancas -s src/Bank.Api -c CobrancasDbContext
```

Repetir para `IdentidadeDbContext`, `ContasDbContext`, `TransferenciasDbContext` e `CartoesDbContext`.

## 4. Migração num banco populado

Coberto por `MigracaoCobrancasTests`. Manualmente, com o Compose numa base da `main`:

1. Subir a `main`, emitir, pagar, cancelar e antecipar algumas cobranças.
2. Trocar para a branch e subir a API (aplica as migrations).
3. Conferir:

```sql
SELECT table_schema, table_name FROM information_schema.tables WHERE table_name IN ('cobrancas', 'recebiveis');
-- esperado: só cobrancas.cobrancas e cobrancas.recebiveis
SELECT conname, conrelid::regclass, confrelid::regclass FROM pg_constraint
WHERE contype = 'f' AND (conrelid::regclass::text LIKE 'cobrancas.%' OR confrelid::regclass::text LIKE 'cobrancas.%');
-- esperado: só fk_recebiveis_cobrancas, de cobrancas.recebiveis para cobrancas.cobrancas
```

4. Reenviar um pagamento e uma antecipação feitos antes da migração, com a mesma chave: mesma resposta,
   sem novo efeito (SC-007).

## 5. Contrato HTTP e evento

- `ContratoHttpCobrancasTests` compara o OpenAPI normalizado das rotas de cobranças e recebíveis com o da
  `main` (SC-002).
- `src/frontend`: `npm run api:tipos` não muda `src/api/schema.d.ts`.
- Pagar uma cobrança com o Compose e conferir na fila `notificacoes.cobrancas.fila` o mesmo corpo e
  cabeçalhos de antes, e as duas notificações gravadas.

## 6. Worker

Subir o Worker e conferir no log uma rodada da rotina de recebíveis (mensagem
`Processamento de {Dia}: ...`) e as métricas `bank.processamento.*` com a etapa `liquidacao`.

## 7. e2e

```powershell
cd ../frontend; npx playwright test
```

Esperado: `recebiveis.spec.ts` e `telasCartao.spec.ts` verdes sem mudança.

## 8. Fechamento

- Comentário na #67 com schema, tabelas movidas, linha de base, histórico próprio, FK interna mantida e o
  que sobrou no `BankDbContext` (outbox, eventos processados, notificações) (SC-008).
- Checkboxes da #65 marcados conforme o executado.
