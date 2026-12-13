# Implementation Plan: Área de notificações para PF e PJ (frontend)

**Branch**: `029-notificacoes-frontend` | **Date**: 2026-12-13 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/029-notificacoes-frontend/spec.md` (issue #72)

## Summary

O frontend ganha a área de notificações sobre a API da spec 028: um sino com a contagem de não lidas
(no topo do menu lateral no desktop e numa barra superior nova no celular), consultada a cada 30 s com
a aba visível; um painel com as 5 mais recentes; e a página `/notificacoes`, com filtro no endereço,
paginação e "Marcar todas como lidas". Cada notificação é um link para o recurso, marcada como lida
sem segurar a navegação. A cobrança é aberta pelo id numa rota que troca o endereço pelo código, e a
PF destinatária de uma cobrança direcionada pendente vê um aviso no lugar do pagamento. No backend, um
acréscimo só de leitura: a notificação de fatura informa competência e sequência, obtidas do contrato
público de Cartões na hora da leitura. O visual segue o
[protótipo aprovado](../../docs/design/prototipo.md#notificações-spec-029).

## Technical Context

**Language/Version**: TypeScript 5.9.3, React 19.3.1, Node 26; C# / .NET 10

**Primary Dependencies**: as atuais (`openapi-fetch`, `react-router`, Vitest, Testing Library, MSW,
Playwright, axe); **nenhuma dependência nova**

**Storage**: nenhum armazenamento novo; contagem e listas só em memória; filtro e página na URL. Backend
sem tabela, coluna ou migration nova

**Testing**: Vitest + Testing Library + MSW (componentes e hooks, com temporizadores falsos); Playwright
+ axe contra o Compose; xUnit v3 + Testcontainers (unitários, integração da rota de notificações e da
consulta de Cartões); testes de arquitetura existentes

**Target Platform**: navegadores atuais, desktop e mobile; contêineres do Compose (sem serviço novo)

**Project Type**: web application (frontend) + web-service (acréscimo de leitura)

**Performance Goals**: contagem nova visível em até 30 s (SC-003); destino aberto em no máximo 2
interações (SC-001); uma consulta extra a Cartões por página de notificações, só quando há faturas

**Constraints**: nenhuma consulta de contagem com a aba oculta (SC-004); WCAG 2.2 AA, só teclado
(SC-005); 320 a 1920 px sem rolagem horizontal (SC-006); nenhuma ação de pagar para cobrança
direcionada (SC-007); contratos só por acréscimo (Princípio V); módulos só pelo contrato público
(Princípio VIII)

**Scale/Scope**: 2 rotas novas, 3 componentes de área (sino, painel, página), 1 caso novo na página de
cobrança, 5 chamadas novas no cliente; backend: 2 campos na resposta e 1 consulta no contrato de
Cartões

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 4 clarificações, protótipo aprovado em `docs/design`, issue #72; branch = pasta | ✅ |
| II. Isolamento de camadas | Endpoint de notificações continua só transporte; a localização das faturas fica na Application de Notificações, pela abstração de Cartões. No frontend, só `src/api/` acessa a rede | ✅ |
| III. Erros padronizados | Nenhum erro novo; o frontend decide pelo `type` (404 `notificacao-nao-encontrada`, `cobranca-nao-encontrada`) e exibe `traceId` em inesperados | ✅ |
| IV. Integridade financeira | Nenhuma operação financeira nova; a página da cobrança direcionada só remove a ação que a API recusa | ✅ |
| V. Contratos versionados | API: 2 campos opcionais na resposta (aditivo). Contrato público de Cartões 1.3.0 → 1.4.0 (aditivo). Frontend v1.5.0. Tipos regenerados do OpenAPI | ✅ |
| VI. Observabilidade | Sem métrica nova (R11); a consulta a Cartões entra no trace da requisição; padrão de rota sem id; nenhum texto de notificação em telemetria | ✅ |
| VII. Testes | Unitários (localização e mapeamento), integração da rota com fatura e com 401, integração da consulta de Cartões, componentes por estado, e2e PF e PJ com axe | ✅ |
| VIII. Módulos | Dono: Notificações (leitura) e Cartões (localização). Notificações já referencia `Cartoes.Contratos`; acrescenta `ReferenciaFatura`, `LocalizacaoFatura` e `LocalizarFaturasAsync`. Sem join entre schemas, nada no Shared Kernel, nenhuma exceção nova | ✅ |
| Restrições: SQL em `.sql` | Nenhum SQL puro: a consulta de Cartões é LINQ | ✅ |
| Restrições: identificadores tipados | `ReferenciaFatura` público em `Cartoes.Contratos`, como `ReferenciaCobranca`; nas fronteiras, UUID | ✅ |
| Restrições: telas desktop e mobile | Protótipo e e2e nos dois; sino em lugares diferentes por largura (R1) | ✅ |
| Restrições: dependência nova justificada | Nenhuma | ✅ |
| Convenções: português | `Sino`, `PainelNotificacoes`, `ProvedorNotificacoes`, `LocalizacaoFatura` | ✅ |

**Resultado pré-pesquisa**: aprovado. **Re-check pós-design**: aprovado, sem itens em Complexity
Tracking.

## Project Structure

### Documentation (this feature)

```text
specs/029-notificacoes-frontend/
├── plan.md
├── research.md                      # R1–R12
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── frontend.md                  # v1.5.0
│   └── bank-api.md                  # acréscimo na resposta; contrato público de Cartões 1.4.0
├── checklists/requirements.md
└── tasks.md                         # /speckit-tasks
```

### Source Code (repository root)

```text
docs/design/                                   # fontes do protótipo (já salvas) e capturas das telas prontas
src/backend/src/Modulos/
├── Cartoes/
│   ├── Bank.Modulos.Cartoes.Contratos/        # ReferenciaFatura, LocalizacaoFatura, IConsultasCartoes (+LocalizarFaturasAsync)
│   └── Bank.Modulos.Cartoes/                  # implementação da consulta (Infrastructure, LINQ sem rastreamento)
└── Notificacoes/Bank.Modulos.Notificacoes/
    ├── Application/Caixa/                     # ListarNotificacoes, MarcarLida: localização das faturas da página
    └── Endpoints/NotificacoesEndpoints.cs     # RecursoResposta com competencia e sequencia
src/backend/tests/                             # unitários, integração (rota, consulta de Cartões), arquitetura
src/frontend/
├── src/
│   ├── App.tsx                                # ProvedorNotificacoes; rotas /notificacoes e /cobrancas/id/:cobrancaId
│   ├── api/{schema.d.ts,cliente.ts}           # tipos regenerados; 4 chamadas de notificações + cobrança por id
│   ├── notificacoes/                          # ProvedorNotificacoes, destino.ts, Sino, PainelNotificacoes, ItemNotificacao
│   ├── formatacao/data.ts                     # formatarTempoRelativo
│   ├── design/componentes/                    # Layout (sino no menu e barra superior), Icones (sino, recibo)
│   ├── paginas/
│   │   ├── notificacoes/Notificacoes.tsx
│   │   ├── cobrancas/{CobrancaPorId,CobrancaAguardandoAprovacao,Cobranca}.tsx
│   │   └── cobrancas/useAtualizacaoAutomatica.ts   # intervalo como parâmetro
│   ├── telemetria/{ponte,telemetria}.ts       # padrão da rota; contagem fora da instrumentação de fetch
│   └── testes/handlers.ts                     # mocks das rotas de notificações
└── e2e/                                       # notificacoes.spec.ts (PF e PJ), apoio
```

**Structure Decision**: a área ganha a pasta `src/notificacoes/` (estado, destino e componentes
usados pelo `Layout` e pela página), no molde de `src/cartao/` e `src/cobrancas/`; a página fica em
`paginas/notificacoes/`. No backend, nada muda de lugar: só acréscimos no contrato de Cartões e na
Application e no endpoint de Notificações.

## Complexity Tracking

Nenhuma violação.
