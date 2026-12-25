---

description: "Lista de tarefas da feature 031-navegacao-faturas"
---

# Tasks: Navegação das faturas sempre pelo mesmo caminho

**Input**: Design documents from `specs/031-navegacao-faturas/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII; spec SC-006). Cada comportamento novo tem o teste escrito antes
e vê esse teste falhar primeiro. Os testes existentes só mudam onde a spec muda o comportamento: "Abrir fatura" e "Ver
faturas" no cartão, "Ver fatura" no aviso do início e o destino da notificação de fatura.

**Organization**: uma fase por história, na ordem de prioridade da spec. Cada fase termina num commit verde. Só o
frontend e a documentação mudam: nenhuma tarefa toca `src/backend/`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `front/` | `src/frontend/` |
| `fs/` | `src/frontend/src/` |
| `fat/` | `src/frontend/src/paginas/faturas/` |
| `e2e/` | `src/frontend/e2e/` |

**Vocabulário**:

- **fatura atual**: a de `periodo === 'atual'` com a maior `sequencia`;
- **destaque**: a fatura mostrada no topo da lista, a indicada pelo endereço ou, sem indicação válida, a atual;
- **origem da lista**: `location.state.lista`, gravado pelos itens da lista.

---

## Phase 1: Setup

**Purpose**: base verde.

- [X] T001 Conferir com `git fetch` se a `main` avançou desde `9e19a29` e, se sim, trazê-la para a branch `031-navegacao-faturas` antes de mexer em `src/`
- [X] T002 Em `front/`, rodar `npm run lint && npm run typecheck && npm test` e registrar o resultado de partida, com o nome de qualquer teste que já falhe

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: regra da fatura atual, endereços da lista, leitura dos parâmetros, componente `Trilha` e massa de teste.
Bloqueia todas as histórias.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase estar verde.

### Testes primeiro

- [X] T003 [P] Criar `fat/faturaAtual.test.ts`, falhando, cobrindo:
  - `faturaAtual(itens)`:
    - com futuras antes da atual, devolve a atual e não `itens[0]`;
    - com a atual nas sequências 1 e 2, devolve a de sequência 2;
    - sem item `periodo === 'atual'`, devolve `null`;
  - `enderecoLista()` devolve `/cartao/faturas`;
  - `enderecoLista({ competencia: '2026-10', sequencia: 1 })` devolve `/cartao/faturas?destaque=2026-10`;
  - com sequência 2, `/cartao/faturas?destaque=2026-10&sequencia=2`;
  - `lerParametrosLista(URLSearchParams)`:
    - `destaque` só vale se casar `^\d{4}-(0[1-9]|1[0-2])$`: `2026-13`, `abc`, `2026-1` e vazio são ignorados;
    - `sequencia` só vale com `destaque`, se for "inteiro ≥ 1"; senão vale 1;
    - `pagina` inválida vale 1;
  - `origemDaLista(state)` aceita só string que começa com `/cartao/faturas` e, fora disso (ausente, outro caminho,
    não string), devolve `/cartao/faturas`.
- [X] T004 [P] Criar `fs/design/componentes/Trilha.test.tsx`, falhando, cobrindo:
  - `nav` com nome acessível "Caminho", contendo uma `ol`;
  - níveis com `para` são links com o `href` certo;
  - o último nível não é link e tem `aria-current="page"`;
  - o separador "›" fica fora da árvore de acessibilidade.
- [X] T005 [P] Em `fs/testes/handlers.ts`, criar massas de faturas reaproveitáveis pelos testes das histórias, sem mudar o handler padrão de `*/api/v1/faturas`:
  - "com futuras": 3 futuras, a atual e 2 passadas, na ordem da API;
  - "atual com 2ª fatura": a mesma competência atual nas sequências 1 e 2;
  - "duas páginas": `totalItens` > 100 com a atual só na página 2;
  - fábrica de `FaturaDetalhadaResposta` para `GET */api/v1/faturas/:competencia`.

### Implementação

- [X] T006 Criar `fat/faturaAtual.ts`, até o T003 passar, com:
  - `faturaAtual`, `enderecoLista`, `lerParametrosLista` e `origemDaLista`, conforme data-model.md;
  - `useFaturaAtual()` sobre `useConsulta`: chama `api.listarFaturas({ tamanhoPagina: 100 })` e lê as páginas
    seguintes enquanto não achar a atual e `paginaAtual × tamanhoPagina < totalItens` (research R1); devolve o estado
    da consulta com a fatura atual ou `null`; `cartao-nao-encontrado` conta como "sem fatura", não como erro;
  - acrescentar ao T003 o caso do hook lendo a segunda página com a massa "duas páginas" do T005.
- [X] T007 Criar `fs/design/componentes/Trilha.tsx` e `Trilha.module.css`, até o T004 passar:
  - props `niveis: { rotulo: string; para?: string }[]`;
  - links com altura mínima de 44 px e foco visível no padrão dos links do design;
  - o texto quebra linha sem rolagem horizontal de 320 a 1920 px.

**Checkpoint**: `npm run lint && npm run typecheck && npm test` verde; commit `feat(faturas): fatura atual, endereços da lista e trilha (spec 031)`.

---

## Phase 3: User Story 1 - Ir do cartão à fatura e voltar pelo mesmo caminho (Priority: P1) 🎯 MVP

**Goal**: cartão com um único link para a lista, a fatura atual igual nas duas telas, destaque da atual no topo da
lista e o "voltar" de cada tela para o nível anterior, mantendo a página.

**Independent Test**: com faturas passadas, atual e futuras, ir do cartão à fatura atual e voltar até o cartão só
pelos links da tela (quickstart, cenário 2).

### Tests for User Story 1

- [X] T008 [P] [US1] Atualizar `fs/paginas/cartao/Cartao.test.tsx`, falhando:
  - com a massa "com futuras", o bloco "Fatura atual" mostra o mês da atual, não o da futura mais distante;
  - a tela tem exatamente um link com nome "Ver faturas", com destino `/cartao/faturas`, e nenhum "Abrir fatura";
  - o link existe também com o bloco carregando, com erro em `*/api/v1/faturas` e sem fatura (FR-002);
  - com a massa "atual com 2ª fatura", o resumo é o da sequência 2.
- [X] T009 [P] [US1] Atualizar `fat/Faturas.test.tsx`, falhando:
  - sem `destaque`, a região "Fatura atual" aparece antes das seções, com mês, situação, valor e vencimento, e a
    atual não aparece de novo nas seções (FR-005, FR-006);
  - sem a atual, não há região de destaque; sem faturas, continua "Nenhuma fatura ainda";
  - cada item, inclusive o destaque, leva `state.lista` com o endereço atual da lista, por exemplo
    `/cartao/faturas?pagina=2`;
  - "Voltar ao cartão" leva a `/cartao`;
  - trocar de página preserva `destaque` e `sequencia` na query (research R7).
- [X] T010 [P] [US1] Criar `fat/Fatura.test.tsx` e mover para ele, sem mudar nada, o bloco `describe('Detalhe da fatura')` de `fat/Faturas.test.tsx`. Com isso, os testes do detalhe e os da lista ficam em arquivos separados e o [P] com o T009 continua valendo. Acrescentar, falhando:
  - com `state.lista = '/cartao/faturas?pagina=2'`, "Voltar às faturas" leva a esse endereço;
  - sem `state`, ou com `state.lista = '/cobrancas'`, leva a `/cartao/faturas` (FR-011, FR-012).
- [X] T011 [P] [US1] Em `e2e/faturas.spec.ts`, acrescentar o caminho cartão → "Ver faturas" → destaque → "Voltar às faturas" → "Voltar ao cartão" (SC-002), e a volta da fatura aberta na página 2 para a página 2 (**feito no Vitest**, em `fat/Faturas.test.tsx`: o e2e precisaria criar mais de 20 faturas). Em `e2e/parcelamento.spec.ts`, com uma compra em 6x, conferir que o cartão e o destaque da lista mostram a mesma fatura atual, com os mesmos valor e situação (SC-004, US1-4)

### Implementation for User Story 1

- [X] T012 [US1] Em `fs/paginas/cartao/Cartao.tsx`:
  - tirar "Ver faturas" do cabeçalho;
  - `FaturaAtual` passa a usar `useFaturaAtual()`, mostra o resumo e termina sempre com o link "Ver faturas" →
    `/cartao/faturas` (contracts/frontend.md, "Tela do cartão");
  - remover "Abrir fatura";
  - atualizar o comentário que cita "a primeira da lista (research R11)".
- [X] T013 [US1] Em `fat/Faturas.tsx` e `fat/Faturas.module.css`:
  - ler a query com `lerParametrosLista`;
  - mostrar a região de destaque da fatura atual (`useFaturaAtual`) entre o `h1` e as seções: `section` com
    `aria-label="Fatura em destaque"` e um `h2` visível "Fatura atual", linha no formato das demais e estilo de destaque (borda e fundo) que
    não depende só de cor;
  - tirar das seções o item com a mesma `competencia` e `sequencia` do destaque;
  - `irParaPagina` preserva `destaque` e `sequencia`;
  - os `Link` dos itens e do destaque passam `state={{ lista: <pathname + search atuais> }}`.
- [X] T014 [US1] Em `fat/Fatura.tsx`, o link "Voltar às faturas" passa a usar `origemDaLista(location.state)`
- [X] T015 [US1] Rodar os testes da fase e `npm run e2e -- e2e/faturas.spec.ts e2e/parcelamento.spec.ts e2e/cartao.spec.ts`. Conferir que `e2e/cartao.spec.ts`, `e2e/faturas.spec.ts` e `e2e/privacidadeCartao.spec.ts`, que clicam em "Ver faturas", continuam passando com o link dentro do bloco. Ajustar só o que depender da posição antiga, no cabeçalho

**Checkpoint**: US1 verde; commit `feat(faturas): o cartão leva à lista, que destaca a fatura atual e volta pelo mesmo caminho (spec 031, US1)`.

---

## Phase 4: User Story 2 - Chegar pela tela inicial ou por uma notificação (Priority: P1)

**Goal**: aviso do início e notificação levam à lista com a fatura indicada em destaque, em qualquer página, com
retorno para a atual quando a indicação é inválida.

**Independent Test**: com uma fatura vencida que não seja a atual, seguir o aviso do início e a notificação dela e
conferir a lista com essa fatura em destaque (quickstart, cenário 3).

### Tests for User Story 2

- [X] T016 [P] [US2] Em `fat/Faturas.test.tsx`, falhando:
  - `?destaque=2026-10` chama `GET */api/v1/faturas/2026-10`, e a região se chama "Fatura em destaque";
  - a atual continua na seção "Fatura atual" (FR-008);
  - `?destaque=2026-10&sequencia=2` pede `sequencia=2` e destaca exatamente essa;
  - um destaque fora da página exibida aparece na página 1, e o item da página 2 igual a ele não se repete;
  - com 404 `fatura-nao-encontrada` ou 400 `validacao`, a região vira "Fatura atual", sem mensagem;
  - com `?destaque=abc`, não há chamada ao detalhe e vale a atual;
  - com 500 no detalhe, só a região mostra o erro com "Tentar de novo", e as seções continuam (research R3).
- [X] T017 [P] [US2] Em `fs/paginas/Inicio.test.tsx`: o aviso de fatura vencida tem o link "Ver faturas" (e não "Ver fatura"), com destino `enderecoLista(faturaDoAviso)`, por exemplo `/cartao/faturas?destaque=2026-09` (FR-009)
- [X] T018 [P] [US2] Em `fs/notificacoes/destino.test.ts`:
  - `fatura` com competência `2026-10` e sequência 1 leva a `/cartao/faturas?destaque=2026-10`; com sequência 2,
    `/cartao/faturas?destaque=2026-10&sequencia=2`;
  - sem competência, leva a `/cartao/faturas`;
  - transferência e cobrança não mudam (FR-010).
- [X] T019 [P] [US2] Em `e2e/faturas.spec.ts`, com `prepararFatura` para uma vencida de mês anterior, seguir o aviso do início e conferir a vencida em destaque e a atual na seção dela. Abrir, voltar, ver o mesmo destaque e voltar de novo ao cartão (US2-1, US2-4). Depois, abrir o destaque, pagar a fatura, voltar à lista e conferir o selo "Paga" no destaque (edge case "Fatura paga a partir de um aviso"). Em `e2e/notificacoes.spec.ts`, clicar na notificação de fatura e conferir que ela fica lida e a lista destaca a fatura notificada (US2-2). **Feito no Vitest** (`PainelNotificacoes.test.tsx`, `Notificacoes.test.tsx` e `fat/Faturas.test.tsx`): a notificação de fatura só nasce da rotina diária do Worker, que os e2e não disparam. Os e2e de `faturas`, `estorno`, `pagamentoParcial`, `parcelamento` e `responsividade` passaram a abrir a atual pela região "Fatura em destaque"

### Implementation for User Story 2

- [X] T020 [US2] Em `fat/Faturas.tsx`:
  - com `destaque` válido, consultar `api.obterFatura(destaque, sequencia)` numa `useConsulta` própria, em paralelo
    com a página e com `useFaturaAtual()`; a atual continua necessária como reserva e para o título (plan.md,
    Performance Goals: até 3 chamadas);
  - 200 → destaque "Fatura em destaque" (ou "Fatura atual", se `periodo === 'atual'` e for a de maior sequência);
  - `fatura-nao-encontrada` ou `validacao` → a atual;
  - outra falha → `AvisoErro` com `aoTentarDeNovo` só na região;
  - carregando → "Carregando a fatura em destaque…".
- [X] T021 [P] [US2] Em `fat/AvisoFatura.tsx`, trocar o link por "Ver faturas" → `enderecoLista(fatura)` e atualizar o comentário do componente
- [X] T022 [P] [US2] Em `fs/notificacoes/destino.ts`, o caso `fatura` passa a usar `enderecoLista`; atualizar o comentário (spec 029, R2, substituída pela spec 031, FR-010)

**Checkpoint**: US2 verde; commit `feat(faturas): aviso do início e notificação levam à lista com a fatura em destaque (spec 031, US2)`.

---

## Phase 5: User Story 3 - Saber onde está (Priority: P2)

**Goal**: trilha "Cartão › Faturas › mês" na lista e na fatura, inclusive no carregamento e no erro, com "Faturas"
indo ao mesmo destino do "voltar".

**Independent Test**: abrir a lista e uma fatura, em desktop e celular, e conferir os níveis e o destino de cada um
(quickstart, cenário 4).

### Tests for User Story 3

- [X] T023 [P] [US3] Em `fat/Faturas.test.tsx`: a navegação "Caminho" mostra "Cartão", como link para `/cartao`, e "Faturas", com `aria-current="page"` (US3-1)
- [X] T024 [P] [US3] Em `fat/Fatura.test.tsx`:
  - a fatura `2026-12` mostra "Cartão › Faturas › Dezembro de 2026";
  - a `2027-05?sequencia=2` mostra "… › Maio de 2027 · 2ª fatura" (US3-2, US3-3);
  - o link "Faturas" tem o mesmo `href` de "Voltar às faturas", com e sem `state.lista` (FR-013);
  - a trilha aparece no carregamento e no erro 404 (FR-014).

### Implementation for User Story 3

- [X] T025 [US3] Em `fat/Faturas.tsx`, acrescentar `<Trilha niveis={[{ rotulo: 'Cartão', para: '/cartao' }, { rotulo: 'Faturas' }]} />` entre "Voltar ao cartão" e o `h1`
- [X] T026 [US3] Em `fat/Fatura.tsx`, acrescentar a `Trilha` no componente externo, fora de `Conteudo`, para aparecer em todos os estados. Os níveis são "Cartão" → `/cartao`, "Faturas" → `origemDaLista(location.state)` e `tituloFatura({ competencia, sequencia })`, montado a partir do endereço

**Checkpoint**: US3 verde; commit `feat(faturas): trilha Cartão › Faturas › fatura (spec 031, US3)`.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [X] T027 [P] Criar `fat/caminhoUnico.test.ts` (SC-001): lê os fontes de `fs/` com `import.meta.glob(['../../**/*.{ts,tsx}', '!../../**/*.test.{ts,tsx}'], { query: '?raw', import: 'default', eager: true })` e falha se algum arquivo fora de `fat/Faturas.tsx` usar `enderecoFatura(` ou montar `` `/cartao/faturas/${ `` num link. `App.tsx` (declaração da rota) e `telemetria/ponte.ts` (comentário e regex) não são links e ficam de fora
- [X] T028 [P] Em `e2e/teclado.spec.ts`, percorrer cartão → lista → fatura → lista → cartão só com Tab e Enter, passando pela trilha (FR-015, SC-005)
- [X] T029 [P] Criar `e2e/telasFaturas.spec.ts`:
  - nas larguras de 320 a 1920 px, sem rolagem horizontal, com alvos de 44 px e axe sem violações (as funções
    `verificar` e `alvosDeToqueAdequados` seguem o padrão de `e2e/telasCartao.spec.ts`), conferir: o cartão, a lista
    com a atual em destaque, a lista aberta pelo aviso com a vencida em destaque e a fatura com a trilha. Em 320 e
    1440 px, conferir também a ordem dos elementos descrita em "Layout por tela" de contracts/frontend.md;
  - com `CAPTURAR_TELAS=1`, gravar em `docs/design/telas/` as capturas
    `{desktop,mobile}-{11-cartao,14-faturas,15-inicio-aviso-fatura,16-fatura}.png` (regeneradas) e
    `{desktop,mobile}-29-faturas-destaque.png` (nova).
- [X] T030 [P] Documentação (FR-017):
  - `docs/design/prototipo.md`: nota de que a spec 031 mudou a navegação das faturas sem protótipo próprio e lista
    das capturas atualizadas e da 29;
  - `docs/desenvolvimento.md`: seção "Navegação das faturas (spec 031)" com os parâmetros `?destaque=AAAA-MM&sequencia=N`,
    a origem da lista em `location.state.lista`, a regra da fatura atual e o comando das capturas;
  - `specs/029-notificacoes-frontend/contracts/frontend.md`: na linha de destinos, marcar o destino `fatura` como
    substituído pela spec 031, com link para `../../031-navegacao-faturas/contracts/frontend.md`.
- [X] T031 Confirmar que `docs/arquitetura.md` não precisa mudar (plan.md, Princípio VIII: nada mudou em módulos, rotas da API, eventos, filas ou rotinas). Rodar `npm run api:tipos` em `front/` e confirmar que `schema.d.ts` fica sem diferença
- [X] T032 Verificação por mutação. Quebrar, um de cada vez, e confirmar que algum teste falha em cada caso:
  - `faturaAtual` voltando a `itens[0]`;
  - a maior sequência virando a menor;
  - a remoção da duplicata;
  - a preservação de `destaque` em `irParaPagina`;
  - o retorno para a atual no 404;
  - `origemDaLista` aceitando qualquer caminho;
  - o link do cartão só no estado pronto;
  - `destinoDe` voltando ao detalhe.
- [X] T033 Em `front/`, executar `npm run lint`, `npm run typecheck`, `npm test`, `npm run build` e `npm run e2e`; tudo verde, em `desktop` e `mobile` (SC-005, SC-006), inclusive os testes existentes que mostram a tela de perfil sem acesso para a PJ em `/cartao/faturas` (edge case "Perfil PJ")
- [X] T034 Executar o [quickstart.md](quickstart.md) (cenários 2 a 6) com `docker compose up -d --build --wait` e atualizar os artefatos de `specs/031-navegacao-faturas/` que divergirem do código. O `Status` da spec continua `Draft`, como nas specs anteriores
- [X] T035 Abrir o PR da branch `031-navegacao-faturas` para `main` com `--assignee @me`, corpo por `--body-file` em UTF-8 e `Closes #73`. Na descrição, registrar "Impacto em `docs/arquitetura.md`: nenhum" com a justificativa do plano. Marcar `[x]` na issue #73 só os itens executados

---

## Dependencies & Execution Order

- **Setup (T001–T002)** → **Foundational (T003–T007)** → histórias.
- **US1 (T008–T015)**: depende só da fundação.
- **US2 (T016–T022)**: o destaque indicado (T020) estende a região criada em US1 (T013). Por isso, US2 vem depois de
  US1. T021 e T022 dependem só da fundação (`enderecoLista`).
- **US3 (T023–T026)**: depende só da fundação (`Trilha`, `origemDaLista`), mas edita `Faturas.tsx` e `Fatura.tsx`,
  já alterados por US1 e US2, então roda depois delas.
- **Polish (T027–T035)**: depois das histórias. T029 precisa das três telas prontas.

Arquivos alterados por mais de uma história, portanto em sequência: `fat/Faturas.tsx`, `fat/Faturas.test.tsx`,
`fat/Fatura.tsx`, `fat/Fatura.test.tsx` e `e2e/faturas.spec.ts`. Os testes [P] de histórias diferentes que tocam o
mesmo arquivo também não rodam em paralelo entre si.

### Parallel Opportunities

- Fundação: T003, T004 e T005; depois T006 e T007
- US1: T008 a T011 · US2: T016 a T019; T021 e T022 · US3: T023 e T024
- Polish: T027 a T030

```text
# Exemplo: testes da US1
T008 Cartao.test.tsx | T009 Faturas.test.tsx | T010 Fatura.test.tsx | T011 e2e faturas + parcelamento
```

---

## Implementation Strategy

1. **MVP**: Setup + Foundational + US1. Corrige a fatura atual do cartão e cria o caminho único com volta pelo mesmo
   caminho.
2. **Incrementos**: US2 (atalhos com destaque) → US3 (trilha) → Polish.
3. Um commit por fase, no mínimo, em Conventional Commits. Um único PR fecha a issue #73.

Entre US1 e US2, o aviso do início e a notificação ainda abrem a fatura direto. A regra "só pela lista" (SC-001) só se
cumpre por inteiro ao fim da US2, e o T027 a verifica no Polish.
