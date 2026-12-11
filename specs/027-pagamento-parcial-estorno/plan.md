# Implementation Plan: Pagamento parcial de fatura e estorno de compra no cartão

**Branch**: `027-pagamento-parcial-estorno` | **Date**: 2026-12-11 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/027-pagamento-parcial-estorno/spec.md` (issue #92)

## Summary

O cliente passa a poder pagar de 30% ao total de uma fatura liberada, e o restante vai com juros para
uma fatura seguinte. Uma compra pode ser estornada pelo cobrador ou pela bandeira.

1. **Pagamento parcial** (R1, R2): valor opcional no `PagarFatura`; `QuitacaoFatura` no Domain separa
   juros de principal.
2. **Estorno nas faturas** (R3): tipos novos de lançamento e apuração do crédito na liberação.
3. **Limite** (R4): liberação própria na bandeira, por abatimento e por uso do crédito.
4. **Dono e transação** (R5): Cartões decide; Cobranças reage por uma interface do contrato de Cartões,
   na mesma transação e com ordem única de bloqueio.
5. **Retorno da bandeira** (R6, R7): o Worker busca os avisos e confirma o recebimento; a bandeira
   aprova sozinha ou por um operador.
6. **Cobrador** (R8): o recebível pendente é suspenso e cancelado; o já recebido é debitado.
7. **Dívida** (R9): em Contas, quitada por qualquer crédito.

## Technical Context

**Language/Version**: C# / .NET 10; TypeScript / React

**Primary Dependencies**: as existentes; **nenhuma nova**

**Storage**: PostgreSQL, uma migration em cada um de `cartoes`, `cobrancas` e `contas`, e duas no banco
da bandeira, para a US1 sair sozinha (R11)

**Testing**: xUnit v3, Testcontainers, exemplos de contrato compartilhados, ArchUnitNET, Vitest e
Playwright (R12)

**Target Platform**: contêineres Linux (Compose) e SDK local

**Project Type**: web-service + worker (Bank), serviço de bandeira e web app

**Performance Goals**: aplicar o estorno de uma compra em 24x em menos de 200 ms de banco (p95); aviso
aplicado em até 1 minuto da decisão (dois intervalos de busca, medido no teste de integração); a dívida acrescenta uma leitura por índice a cada crédito

**Constraints**: saldo e total de fatura nunca negativos; fatura paga nunca muda; limite disponível
nunca passa do total; contratos HTTP só com acréscimos; nenhuma chamada à bandeira dentro da transação
do estorno; bloqueio explícito na ordem cobrança → recebível → cartão → carteira

**Scale/Scope**: 4 histórias; 3 módulos, a bandeira e o frontend; 2 rotas novas no Bank e 8 na bandeira

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec esclarecida; issue #92; branch = pasta; ajustes do plano já na spec | ✅ |
| II. Camadas | Regras no Domain; endpoints só transportam | ✅ |
| III. ProblemDetails | 400 por campo; `type` novos documentados em [bank-api.md](contracts/bank-api.md) | ✅ |
| IV. Integridade financeira | Uma transação por fluxo; `IReacaoEstorno` síncrona; idempotência; lançamentos imutáveis e compensatórios; bloqueio explícito | ✅ |
| V. Contratos | HTTP e eventos só com acréscimos; consumidores internos ajustados no mesmo PR | ✅ |
| VI. Observabilidade | Métricas e spans (R10), sem dado sensível | ✅ |
| VII. Qualidade | Unidade, propriedade, integração, contrato, arquitetura e e2e (R12) | ✅ |
| VIII. Módulos | Ver abaixo | ✅ |
| Serviço externo | Cliente com TLS, chave, tempo limite e circuito; pedido e liberações pelo outbox; nova tentativa só em operação idempotente | ✅ |
| Bandeira | Continua sem referência ao backend; camadas por namespace | ✅ |
| SQL em `.sql`, ids tipados, duas larguras | Preenchimento de `faturas` em `.sql`; `EstornoId`, `DividaId`, `PagamentoDividaId`; US4 | ✅ |

**Princípio VIII**:

- **Módulos donos**: Cartões (estorno, faturas), Cobranças (pedido, recebível), Contas (dívida).
- **Contratos**: acréscimos em Cartões (`IEstornosCartoes`, `IReacaoEstorno`) e Contas
  (`DebitarOuEndividarAsync`). Ver [contratos-publicos.md](contracts/contratos-publicos.md).
- **Dados**: cada módulo no próprio schema; entre eles, só ids.
- **Comunicação**: síncrona onde há dinheiro; outbox para a bandeira.
- **Shared Kernel** e **exceções de arquitetura**: nada novo.

**Pré-pesquisa**: aprovado. **Pós-design**: aprovado.

## Project Structure

### Documentation (this feature)

```text
specs/027-pagamento-parcial-estorno/
├── spec.md, plan.md, research.md, data-model.md, quickstart.md
├── contracts/
│   ├── bank-api.md
│   ├── bandeira-api.md            # e eventos
│   └── contratos-publicos.md
├── checklists/requirements.md
└── tasks.md                       # /speckit-tasks
```

### Source Code (repository root)

```text
src/backend/src/Modulos/
├── Cartoes/
│   ├── Bank.Modulos.Cartoes.Contratos/    # IEstornosCartoes, IReacaoEstorno, erros
│   └── Bank.Modulos.Cartoes/
│       ├── Domain/                        # QuitacaoFatura, ApuracaoCreditos, Estorno, EstornoId (novos);
│       │                                  # Fatura, LancamentoFatura (alterados)
│       ├── Application/Faturas/           # PagarFatura, SimularPagamento, ConsultarFaturas
│       ├── Application/Estornos/          # EstornosCartoes, ReceberAvisosEstorno, ExpirarEstornos
│       ├── Application/Processamento/     # ProcessarCartoesDoDia: apuração e encerramento
│       ├── Application/BandeiraExterna/   # avisos e eventos novos
│       ├── Infrastructure/                # cliente, consumidores, rotinas, persistência e migration
│       └── Endpoints/FaturasEndpoints.cs
├── Cobrancas/Bank.Modulos.Cobrancas/
│   ├── Domain/                            # Recebivel (suspensão), EstornoCobranca
│   ├── Application/Estornos/              # SolicitarEstorno, ReacaoEstorno
│   ├── Infrastructure/Persistencia/
│   └── Endpoints/                         # cobranças e recebíveis
└── Contas/
    ├── Bank.Modulos.Contas.Contratos/     # DebitarOuEndividarAsync, tipos
    └── Bank.Modulos.Contas/               # Divida, MovimentacaoContas, migration, carteira

src/backend/tests/                         # unidade, integração, contrato
src/bandeira/src/Bandeira.Api/             # estornos, avisos, liberações, operador, rotina
src/bandeira/tests/Bandeira.Tests/
src/frontend/src/paginas/                  # faturas, cobranças, recebíveis, carteira, extrato
src/frontend/e2e/                          # pagamento parcial e estorno
docker-compose.yml                         # chave do operador e prazos
```

**Structure Decision**: estrutura atual do monólito modular e da bandeira; nenhum projeto novo.

## Ordem de implementação sugerida

1. Migration de Cartões e colunas de `faturas`, com a suíte atual verde.
2. Pagamento parcial completo no backend (US1). **Entregável sozinho.**
3. Bandeira: estornos, avisos, liberações, operador e rotina.
4. Contas: dívida. Cobranças: suspensão do recebível.
5. Estorno pelo cobrador (US2): pedido, avisos, aplicação, apuração, expiração.
6. Estorno pela bandeira (US3).
7. Testes de propriedade e concorrência.
8. Frontend e e2e (US4).
9. Documentação e validação pelo quickstart.

## Riscos

| Risco | Tratamento |
| --- | --- |
| PR grande (3 módulos, bandeira, telas) | commits por etapa; o passo 2 pode virar um PR próprio |
| `CreditarAsync` afeta todo crédito | regra num só ponto; testes de Transferências e Cobranças com e sem dívida |
| Deadlock entre pedido, decisão e pagamento | ordem única de bloqueio e teste de concorrência |
| Limite divergente entre Bank e bandeira | teste de propriedade do SC-003; a bandeira recusa o excesso e o caso vai para a DLQ |

## Complexity Tracking

Nenhuma violação a justificar.
