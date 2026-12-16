# Implementation Plan: Cobranças recebidas pela PF: aprovar, recusar e expirar

**Branch**: `030-cobrancas-recebidas` | **Date**: 2026-12-15 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/030-cobrancas-recebidas/spec.md` (issue #70)

## Summary

Completa a cobrança direcionada, no backend e no frontend:

1. **Prazo e expiração** (R1, R2, R8, R9): `valida_ate` na cobrança, situação efetiva em toda leitura e ação, e
   rotina no Worker que registra a expiração.
2. **Recusa e lista de recebidas** (R5, R6): duas rotas novas para a PF.
3. **Eventos e notificações** (R7): `cobranca.recusada`, `cobranca.expirada` e `cobranca.cancelada`, com três
   consumidores em Notificações.
4. **Telas da PF** (R12 a R14): aprovação com parcelas, recusa, lista e bloco no Início.
5. **Telas da PJ**: envio para uma pessoa, com prazo, e acompanhamento das situações novas.

A aprovação (`POST /cobrancas/{id}/aprovar`) já existe; aqui ela ganha a tela e passa a respeitar o prazo.

## Technical Context

**Language/Version**: C# / .NET 10; TypeScript 5.9.3, React 19.3.1, Node 26

**Primary Dependencies**: as existentes; **nenhuma nova** (R16)

**Storage**: PostgreSQL. Uma migration em `cobrancas` (3 colunas, restrições, 1 índice e preenchimento das pendentes
direcionadas). Notificações sem migration

**Testing**: xUnit v3, Testcontainers (PostgreSQL e RabbitMQ), ArchUnitNET; Vitest, Testing Library e MSW; Playwright
e axe contra o Compose. Expiração com relógio falso e, no e2e, com `valida_ate` antedatado (R15)

**Target Platform**: contêineres do Compose; navegadores atuais, desktop e celular

**Project Type**: web application (monólito modular com API e Worker, mais frontend)

**Performance Goals**: aviso de pagamento ou recusa em até 1 minuto e de expiração em até 15 (SC-002); lista e rotina
com índice próprio (data-model.md §1)

**Constraints**: nenhuma aprovação depois do prazo, mesmo com o Worker parado (SC-003); uma única situação definitiva
por cobrança, sem compra nem limite residuais (SC-004); contratos só com acréscimos; cobrança por link inalterada;
WCAG 2.2 AA, de 320 a 1920 px

**Scale/Scope**: 5 histórias; 2 módulos (Cobranças e Notificações); 2 rotas novas e 7 com acréscimos; 3 eventos, 3
consumidores e 1 rotina; 1 rota nova no frontend, 2 telas novas e 5 alteradas

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 6 clarificações; issue #70; branch = pasta | ✅ |
| II. Camadas | Situação efetiva e transições no Domain; casos de uso na Application; endpoints só transportam | ✅ |
| III. ProblemDetails | Nenhum `type` novo; 400 por campo em `prazoDias`; `cobranca-nao-pendente` mantém o `type` (R11) | ✅ |
| IV. Integridade financeira | Aprovação pelo caminho atômico e idempotente atual; bloqueio pessimista da cobrança (R4); eventos pelo outbox na mesma transação; valores com `moeda` | ✅ |
| V. Contratos | HTTP, eventos e frontend só com acréscimos; eventos no passado e versionados | ✅ |
| VI. Observabilidade | Métricas e logs abaixo, só com ids | ✅ |
| VII. Qualidade | Unidade, integração (401, 403, 404, 409), contrato, migration, concorrência, componentes e e2e | ✅ |
| VIII. Módulos | Ver abaixo | ✅ |
| SQL em `.sql` | Preenchimento em `Sql/Procedures/`; `BloquearCobranca.sql` atualizado; o resto em LINQ | ✅ |
| Identificadores tipados | Nenhum novo | ✅ |
| Telas desktop e mobile | Layout de cada tela nas duas larguras em [frontend.md](contracts/frontend.md#layout-por-tela), validado no e2e | ✅ |
| Dependência nova | Nenhuma | ✅ |

**Princípio VIII**:

- **Donos**: Cobranças (prazo, situações, rotas, eventos, rotina) e Notificações (três tipos e consumidores).
- **Contratos públicos**: acréscimo de `CobrancaRecusadaV1`, `CobrancaExpiradaV1` e `CobrancaCanceladaV1` em
  `Cobrancas.Contratos`. De Identidade e Cartões, só o que já é usado.
- **Dados**: só o schema `cobrancas` muda. Notificações recebe tudo no evento.
- **Comunicação**: aprovação → Cartões continua síncrona na transação; avisos por evento.
- **Shared Kernel e exceções de arquitetura**: nada novo.
- **`docs/arquitetura.md`**:

| Seção | Mudança |
| --- | --- |
| 1. Contexto | descrição da PF: aprova ou recusa cobranças recebidas |
| 2. Containers | nenhuma |
| 3. Componentes da API | descrição de Cobranças: cobrança direcionada com prazo, aprovação e recusa |
| 4. Componentes do Worker | rotina de expiração; três eventos na relação com Notificações; texto das rotinas |
| 5. Eventos | fluxograma e três linhas na tabela |

**Pré-pesquisa**: aprovado. **Pós-design**: aprovado, sem itens em Complexity Tracking.

## Observabilidade

| Sinal | Onde | Nome |
| --- | --- | --- |
| Contador | API, `Bank.Cartoes` | `bank.cobrancas.recusadas` (recusa pela PF, não pela bandeira) |
| Contador | Worker, `Bank.Processamento` | `bank.cobrancas.expiradas` |
| Contador existente | Worker | `bank.processamento.falhas` com `etapa=expiracao` |
| Contadores existentes | Worker | notificações criadas e ignoradas, com os tipos novos |
| Log | API e Worker | cobrança recusada e cobrança expirada, só com o id |

## Project Structure

### Documentation (this feature)

```text
specs/030-cobrancas-recebidas/
├── spec.md, plan.md, research.md, data-model.md, quickstart.md
├── contracts/{bank-api,eventos,frontend}.md
├── checklists/requirements.md
└── tasks.md                          # /speckit-tasks
```

### Source Code (repository root)

```text
src/backend/src/Modulos/
├── Cobrancas/
│   ├── Bank.Modulos.Cobrancas.Contratos/   # CobrancaRecusadaV1, CobrancaExpiradaV1, CobrancaCanceladaV1 (novos)
│   └── Bank.Modulos.Cobrancas/
│       ├── Domain/                         # Cobranca (prazo, StatusEm, Recusar, Expirar), eventos, ErrosCobranca
│       ├── Application/Cobrancas/          # RecusarCobranca, ListarCobrancasRecebidas (novos); EmitirCobranca,
│       │                                   # CancelarCobranca, AprovarCobranca, ExecucaoPagamentoCobranca (alterados)
│       ├── Application/Processamento/      # ExpirarCobrancas (novo)
│       ├── Application/Observabilidade/    # métricas
│       ├── Infrastructure/Persistencia/    # configuração, consultas, repositório, eventos, migration, Sql/
│       ├── Infrastructure/Processamento/   # ExpiracaoCobrancasHospedada (novo)
│       ├── Endpoints/CobrancasEndpoints.cs
│       └── ModuloCobrancas.cs
└── Notificacoes/Bank.Modulos.Notificacoes/
    ├── Domain/                             # TipoNotificacaoCliente e fábricas em NotificacaoCliente
    ├── Application/Notificacoes/           # NotificarCobrancaRecusada, Expirada e Cancelada (novos)
    ├── Infrastructure/Mensageria/          # LeitorEventoCobranca, manipuladores, assinaturas
    └── ModuloNotificacoes.cs
src/backend/tests/                          # unidade, integração, contrato, arquitetura
src/frontend/
├── src/
│   ├── api/                                # schema.d.ts regenerado, cliente.ts, erros.ts
│   ├── App.tsx, design/componentes/        # rota, Layout (menu da PF), SeloSituacao
│   ├── paginas/Inicio.tsx                  # BlocoCobrancas
│   └── paginas/cobrancas/                  # CobrancasRecebidas, AprovarCobranca, CobrancaEncerrada (novos);
│                                           # Cobranca, NovaCobranca, Cobrancas, DetalheCobranca (alterados);
│                                           # CobrancaAguardandoAprovacao (removido)
└── e2e/                                    # cobrancasRecebidas.spec.ts, apoioCartao.ts; notificacoes e telas ajustados
docs/arquitetura.md, docs/design/prototipo.md
```

**Structure Decision**: estrutura atual do monólito modular e do frontend; nenhum projeto novo.

## Ordem de implementação sugerida

1. **Base** (Cobranças): migration, prazo na emissão, situação efetiva nas consultas e nas ações existentes.
2. **US1**: tela de aprovação, sobre a rota que já existe.
3. **US2**: `GET /recebidas`, lista, bloco no Início e menu.
4. **US3**: recusa, `cobranca.recusada`, notificação e ação na tela.
5. **US4**: emissão pela tela, acompanhamento, `cobranca.cancelada` e notificação.
6. **US5**: rotina, `cobranca.expirada` e notificação.
7. Concorrência, e2e completo, `docs/arquitetura.md`, capturas das telas e quickstart.

## Riscos

| Risco | Tratamento |
| --- | --- |
| Regra da situação efetiva divergir entre o Domain e a consulta SQL | teste de integração compara a lista, os filtros e o detalhe no último dia e no dia seguinte |
| Esquecer uma coluna em `BloquearCobranca.sql` | os testes de aprovação, recusa e cancelamento passam por ela |
| Aprovação e expiração simultâneas | bloqueio da cobrança e teste de concorrência com a bandeira simulada lenta |
| `POST /cobrancas/{id}/cancelar` passa a publicar evento | teste de regressão: cancelar por link não gera notificação |
| Testes e2e da spec 029 esperam o aviso "ainda não disponível" | atualizados na US1, junto com a captura `24-cobranca-direcionada` |
| Virada do dia durante os testes | relógio falso; no e2e, antedatar pelo menos um dia |
| PR grande | commits por história |

## Complexity Tracking

Nenhuma violação a justificar.
