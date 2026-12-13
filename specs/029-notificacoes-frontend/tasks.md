---

description: "Lista de tarefas da feature 029-notificacoes-frontend"
---

# Tasks: Área de notificações para PF e PJ (frontend)

**Input**: Design documents from `specs/029-notificacoes-frontend/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII; spec FR-024). Todo comportamento novo tem o teste
escrito antes e falhando primeiro. Os testes existentes só mudam onde a spec muda o comportamento: o
`Layout` com o sino e a página da cobrança da PF destinatária de uma cobrança direcionada.

**Organization**: uma fase por história, na ordem de prioridade da spec. Cada fase termina num commit
verde. As US1 + US2 juntas já entregam a área utilizável (sino, painel e abertura do recurso).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `mno/` | `back/src/Modulos/Notificacoes/Bank.Modulos.Notificacoes/` |
| `mca/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes/` |
| `mcac/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes.Contratos/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `front/` | `src/frontend/` |
| `fs/` | `src/frontend/src/` |
| `e2e/` | `src/frontend/e2e/` |

**Textos e privacidade**: título, mensagem e ids de notificação não entram em atributos de telemetria
nem em logs (contracts/frontend.md, "Telemetria"). Textos de tela exatamente como em
[contracts/frontend.md](contracts/frontend.md).

---

## Phase 1: Setup

**Purpose**: base verde e protótipo versionado.

- [X] T001 Versionar as fontes do protótipo aprovado em `docs/design/fontes/notificacoes/` (11 pranchas `.dc.html` e `canvas.json`) e a seção "Notificações (spec 029)" em `docs/design/prototipo.md` (feito antes do plano)
- [X] T002 Rodar `dotnet test --solution src/backend/Bank.slnx` e, em `front/`, `npm run lint && npm run typecheck && npm test` na branch `029-notificacoes-frontend`, e registrar que tudo está verde
- [X] T003 Mover a issue #72 para "In progress" no projeto BANK com assignee `@me`, se ainda não estiver

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: acréscimo de leitura no backend (R2), tipos e cliente da API, mocks, formatação, destino e
estado da contagem. Bloqueia todas as histórias.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase estar verde.

### Backend: testes primeiro

- [X] T004 [P] Acrescentar em `ut/Application/Cartoes/ConsultasCartoesTests.cs` os casos de `LocalizarFaturasAsync`: coleção vazia devolve vazio sem consultar; devolve "`Competencia` `AAAA-MM`" e "`Sequencia` ≥ 1" de cada fatura do titular; fatura adiantada da mesma competência com `Sequencia` 2; fatura de outro titular e id inexistente ficam fora do resultado
- [X] T005 [P] Acrescentar em `ut/Application/Notificacoes/CaixaNotificacoesTests.cs` (com um dublê de `IConsultasCartoes`): listar uma página com transferência, cobrança e duas faturas chama `LocalizarFaturasAsync` uma vez, só com os ids de fatura e o usuário da página; página sem fatura não chama; fatura não localizada fica com competência e sequência nulas; marcar como lida uma notificação de fatura devolve a localização
- [X] T006 [P] Acrescentar em `it/NotificacoesClienteTests.cs`: `GET /api/v1/notificacoes` com uma notificação `FaturaFechada` traz `recurso.competencia` e `recurso.sequencia` da fatura em Cartões; transferência e cobrança trazem os dois `null`; `POST /api/v1/notificacoes/{id}/lida` também traz os campos; notificação de fatura gravada sem nenhum campo novo (como as anteriores a esta spec) também os traz
- [X] T007 [P] Criar `it/LocalizarFaturasTests.cs` (Testcontainers, no padrão de `it/CartoesTests.cs`): `IConsultasCartoes.LocalizarFaturasAsync` contra o PostgreSQL devolve competência `AAAA-MM` e sequência das faturas do titular, inclusive a fatura adiantada com `Sequencia` 2 na mesma competência; fatura de outro titular e id inexistente ficam fora; coleção vazia não executa consulta
- [X] T008 [P] Acrescentar em `it/ContratoHttpNotificacoesTests.cs` e `it/OpenApiTests.cs` os campos opcionais `recurso.competencia` (`string`, nulo) e `recurso.sequencia` (`integer`, nulo), sem remover nem tornar obrigatório nenhum campo existente (contrato só por acréscimo)
- [X] T009 [P] Conferir em `arq/` que Notificações continua dependendo só dos contratos de Identidade, Transferências, Cobranças e Cartões, e conferir que `ReferenciaFatura` é coberto pela regra de identificadores tipados (se a regra usar uma lista explícita de tipos, acrescentá-lo a ela; não criar lista nova), com a lista de exceções vazia

### Backend: implementação

- [X] T010 Criar `mcac/ReferenciaFatura.cs` (`public readonly record struct ReferenciaFatura(Guid Valor) : IIdentificador<ReferenciaFatura>`, no molde de `mcac/ReferenciaCobranca.cs`) e `mcac/LocalizacaoFatura.cs` (`public sealed record LocalizacaoFatura(ReferenciaFatura Fatura, string Competencia, int Sequencia)`), e acrescentar a `mcac/IConsultasCartoes.cs` `Task<IReadOnlyDictionary<ReferenciaFatura, LocalizacaoFatura>> LocalizarFaturasAsync(UsuarioId titular, IReadOnlyCollection<ReferenciaFatura> faturas, CancellationToken cancellationToken)`, com o comentário do contrato 1.4.0 (contracts/bank-api.md §3)
- [X] T011 Implementar `LocalizarFaturasAsync` em `mca/Application/Cartoes/ConsultasCartoes.cs` (e na consulta de faturas da `Infrastructure` que ele usar): uma consulta LINQ sem rastreamento e sem transação, por `id IN (...)` e titular do cartão; coleção vazia não consulta; competência formatada `yyyy-MM` com `CultureInfo.InvariantCulture` (T004 e T007 verdes)
- [X] T012 Em `mno/Application/Caixa/`: criar a localização de recursos usada por `ListarNotificacoes.cs` e `MarcarLida.cs`, que junta as notificações de `RecursoTipo == "fatura"` da página, chama `IConsultasCartoes.LocalizarFaturasAsync` uma vez e devolve, para cada notificação, a `LocalizacaoFatura` ou nulo; os dois casos de uso passam a devolver a notificação com a localização (sem mudar `NotificacaoCliente` nem gravar nada) (T005 verde)
- [X] T013 Em `mno/Endpoints/NotificacoesEndpoints.cs`: `RecursoResposta` ganha `string? Competencia` e `int? Sequencia`, preenchidos só para fatura localizada, na listagem e na marcação como lida (T006 e T008 verdes)
- [X] T014 Atualizar o comentário de versão em `mcac/IConsultasCartoes.cs` para "Contrato 1.4.0 (specs/029-notificacoes-frontend, contracts/bank-api.md)" e registrar em `specs/028-notificacoes-clientes/contracts/bank-api.md` uma nota de que as rotas ficam sob `/api/v1` (`/api/v1/notificacoes`, como em execução) e de que a spec 029 acrescentou `recurso.competencia` e `recurso.sequencia`

### Frontend: testes primeiro

- [X] T015 [P] Acrescentar em `fs/formatacao/data.test.ts` os casos de `formatarTempoRelativo(iso, agora)`: "agora" (< 1 min), "há N min", "há N h" (mesmo dia), "ontem", "10 dez" e "10 dez 2025" (ano diferente do atual), no fuso de Brasília, sem depender da cultura do ambiente
- [X] T016 [P] Criar `fs/notificacoes/destino.test.ts`: `transferencia` → `/transferencias/{id}`; `cobranca` → `/cobrancas/id/{id}`; `fatura` com `competencia` `2026-12` e `sequencia` 1 → `/cartao/faturas/2026-12`; com `sequencia` 2 → `/cartao/faturas/2026-12?sequencia=2`; `fatura` sem competência → `/cartao/faturas`; tipo de recurso desconhecido → `null`
- [X] T017 [P] Acrescentar em `fs/paginas/cobrancas/` (teste do hook, novo `useAtualizacaoAutomatica.test.ts`) com temporizadores falsos: intervalo padrão de 5 s mantido; intervalo de 30 s quando informado; nenhuma chamada com a aba oculta; uma chamada ao voltar à aba; sem chamadas sobrepostas
- [X] T018 [P] Criar `fs/notificacoes/ProvedorNotificacoes.test.tsx`: contagem começa desconhecida; `atualizarContagem()` com sucesso guarda o número; falha volta a desconhecida sem lançar; 401 não muda o estado (a sessão trata); `abrir(notificacao)` numa não lida chama `POST /notificacoes/{id}/lida` uma vez e depois atualiza a contagem; numa lida não chama; falha ou 404 na marcação não lança

### Frontend: implementação

- [X] T019 Com a API desta branch no Compose (`docker compose up -d --build --wait`), regenerar `fs/api/schema.d.ts` com `npm run api:tipos` (em `front/`) e conferir que traz as rotas `/api/v1/notificacoes*`, `recurso.competencia`/`recurso.sequencia` e, na cobrança, `tipo` e `destinatario`
- [X] T020 Em `fs/api/cliente.ts`: tipos `Notificacao`, `PaginaNotificacoes` e as chamadas `listarNotificacoes(pagina, tamanho, somenteNaoLidas)`, `contarNotificacoesNaoLidas()`, `marcarNotificacaoLida(notificacaoId)` (esperado `notificacao-nao-encontrada`), `marcarTodasNotificacoesLidas()` e `consultarCobrancaPorId(cobrancaId)` (`GET /api/v1/cobrancas/{cobrancaId}`, esperado `cobranca-nao-encontrada`), no padrão de `chamar`
- [X] T021 [P] Acrescentar em `fs/testes/handlers.ts` os handlers MSW das quatro rotas de notificações e de `GET /api/v1/cobrancas/{cobrancaId}`, com notificações dos cinco tipos (`TransferenciaRecebida`, `PagamentoCobrancaAprovado`, `NovaCobranca`, `FaturaFechada`, `FaturaAVencer`), uma com tipo e recurso desconhecidos, lidas e não lidas, e textos iguais aos do backend (`NotificacaoCliente.cs`)
- [X] T022 [P] Implementar `formatarTempoRelativo` em `fs/formatacao/data.ts` (R9) (T015 verde)
- [X] T023 [P] Criar `fs/notificacoes/destino.ts` com `destinoDe(notificacao): string | null` (R5) (T016 verde)
- [X] T024 [P] Em `fs/paginas/cobrancas/useAtualizacaoAutomatica.ts`: aceitar `intervaloMs` opcional (padrão `INTERVALO_ATUALIZACAO_MS` = 5 s), sem mudar os chamadores atuais (T017 verde)
- [X] T025 Criar `fs/notificacoes/ProvedorNotificacoes.tsx` (contexto com `contagem: number | null`, `atualizarContagem()`, `abrir(notificacao)` e o sinal de "lista mudou" para o painel e a página) e montá-lo em `fs/App.tsx`, acima de `<Routes>` e abaixo do provedor de sessão; só consulta com sessão ativa (T018 verde)

**Checkpoint**: backend com a fatura localizada, tipos e cliente da API, mocks e estado da contagem prontos.

---

## Phase 3: User Story 1 - Ver quantas notificações não lidas existem (Priority: P1) 🎯 MVP

**Goal**: sino com a contagem em todas as páginas com o `Layout`, atualizada a cada 30 s com a aba
visível, anunciada ao leitor de tela.

**Independent Test**: usuário com 3 não lidas vê 3 no sino; uma nova aparece sem recarregar; com 0, sem
número e nome "Notificações, nenhuma não lida"; com 134, "99+".

### Tests for User Story 1

- [ ] T026 [P] [US1] Criar `fs/notificacoes/Sino.test.tsx` (MSW e temporizadores falsos): nome acessível "Notificações, 3 não lidas", "Notificações, 1 não lida", "Notificações, nenhuma não lida" e "Notificações" (contagem desconhecida); número visível `aria-hidden` com "3", "99+" para 134 e nenhum com 0 ou falha; consulta ao montar e a cada 30 s; nenhuma com `document.visibilityState = 'hidden'`; uma ao voltar; a região `role="status"` fica vazia no primeiro valor e anuncia "4 notificações não lidas" quando muda de 3 para 4, uma vez só; falha na contagem não mostra mensagem de erro
- [ ] T027 [P] [US1] Ampliar `fs/App.test.tsx`: PF e PJ veem o sino no menu lateral no desktop e na barra superior (`header`) no celular, com a barra inferior ainda com 4 itens; `LayoutEtapas` (transferir) não tem sino

### Implementation for User Story 1

- [ ] T028 [P] [US1] Acrescentar `IconeSino` em `fs/design/componentes/Icones.tsx` (traço, `aria-hidden`), no estilo dos ícones existentes
- [ ] T029 [US1] Criar `fs/notificacoes/Sino.tsx` e `fs/notificacoes/Sino.module.css`: botão de 44 × 44 px com `aria-expanded` e `aria-controls`, número sobre o sino (cor `--cor-erro`, borda branca de 2 px, "99+" acima de 99), região `role="status"` educada, e `useAtualizacaoAutomatica(true, atualizarContagem, 30_000)` mais a consulta ao montar (R4, R7) (T026 verde)
- [ ] T030 [US1] Em `fs/design/componentes/Layout.tsx` e `Layout.module.css`: no desktop, o sino à direita da marca no topo do menu lateral; no celular, barra superior nova (`header`, 64 px, fundo `--cor-superficie`, borda inferior) com `Marca` e o sino, visível só abaixo de 1024 px; conteúdo sem sobreposição e "Pular para o conteúdo" ainda primeiro (R1) (T027 verde)

**Checkpoint**: sino visível e atualizado sozinho em PF e PJ.

---

## Phase 4: User Story 2 - Ler as notificações e abrir o recurso (Priority: P1)

**Goal**: painel com as 5 mais recentes; abrir uma notificação marca como lida e leva ao recurso; "Ver
todas" leva ao histórico paginado; cobrança abre pelo id e fatura exata pela localização.

**Independent Test**: com notificações de transferência, cobrança e fatura, abrir cada uma pelo painel e
pela página e conferir o destino e o sino diminuindo.

### Tests for User Story 2

- [ ] T031 [P] [US2] Criar `fs/notificacoes/ItemNotificacao.test.tsx`: um único link por item com nome que inclui título e "Não lida" (só nas não lidas); `<time dateTime>` com o texto relativo e `title` com a data completa (`formatarDataHora`); recurso desconhecido vira `<button>` que só marca como lida; não lida com selo visível na variante da página e texto só para leitor de tela na variante do painel
- [ ] T032 [P] [US2] Criar `fs/notificacoes/PainelNotificacoes.test.tsx`: clicar no sino abre o painel "Notificações recentes" com as 5 mais recentes (consulta `pagina=1&tamanhoPagina=5` a cada abertura) e o foco no título; Tab percorre itens e "Ver todas"; Esc, clique fora e novo clique no sino fecham e devolvem o foco ao sino; abrir uma notificação não lida fecha o painel, navega ao destino e diminui o sino; "Ver todas" navega para `/notificacoes`; falha ao marcar como lida não impede a navegação (FR-015); clique duplo não gera contagem negativa; o sino tem `aria-expanded` falso, verdadeiro com o painel aberto e falso de novo ao fechar (FR-006); o painel não tem filtro, paginação nem "Marcar todas como lidas" (FR-028)
- [ ] T033 [P] [US2] Criar `fs/paginas/cobrancas/CobrancaPorId.test.tsx`: `/cobrancas/id/{id}` mostra "Carregando a cobrança…", depois troca o endereço por `/c/{codigo}` com `replace` (voltar não passa pela rota); 404 mostra "Cobrança não encontrada"; erro inesperado mostra `AvisoErro` com "Tentar de novo"
- [ ] T034 [P] [US2] Criar `fs/paginas/notificacoes/Notificacoes.test.tsx` (lista): título "Notificações"; lista das mais recentes para as mais antigas como a API devolve; 20 por página com Anterior/Próxima no desktop e "Carregar mais" no celular; abrir uma notificação da página marca como lida e navega como no painel
- [ ] T035 [P] [US2] Acrescentar em `fs/telemetria/telemetria.test.ts` (teste de `padraoDaRota`) `/cobrancas/id/{uuid}` → `/cobrancas/id/:id`, e conferir que a instrumentação de `fetch` ignora `GET /api/v1/notificacoes/nao-lidas/contagem`

### Implementation for User Story 2

- [ ] T036 [P] [US2] Criar `fs/notificacoes/ItemNotificacao.tsx` (variantes `painel` e `pagina`): ícone por recurso (transferência, cobrança, fatura; decorativo), título, mensagem, tempo relativo; não lida com fundo `--cor-primaria-suave`, ponto azul e título 600; `<Link to={destino}>` com `onClick` que chama `abrir`, ou `<button>` sem destino (R5) (T031 verde)
- [ ] T037 [US2] Criar `fs/notificacoes/PainelNotificacoes.tsx` e o CSS: padrão de divulgação, `section` rotulada, consulta a cada abertura, foco no título (`tabIndex=-1`), Esc no painel, `pointerdown` fora, posição à direita do sino no desktop (400 px, sobre o conteúdo) e na largura da tela abaixo da barra superior no celular, com altura máxima e rolagem própria; ligar ao `Sino` (R6) (T032 verde)
- [ ] T038 [US2] Criar `fs/paginas/cobrancas/CobrancaPorId.tsx` e a rota `/cobrancas/id/:cobrancaId` em `fs/App.tsx` (`RotaProtegida`, PF e PJ), reaproveitando a moldura e o "não encontrada" de `Cobranca.tsx` (R3) (T033 verde)
- [ ] T039 [US2] Criar `fs/paginas/notificacoes/Notificacoes.tsx` com `ListaPaginada` (rótulo "Lista de notificações", 20 por página) e `ItemNotificacao` variante `pagina`, e a rota `/notificacoes` em `fs/App.tsx` dentro do `Layout` (nenhum item de menu ativo); `useTitulo('Notificações')` (T034 verde)
- [ ] T040 [US2] Em `fs/telemetria/ponte.ts` e `fs/telemetria/telemetria.ts`: padrão `/cobrancas/id/:id` e a contagem em `ignoreUrls` da instrumentação de `fetch` (R11) (T035 verde)

**Checkpoint**: MVP — sino, painel, abertura dos três recursos e histórico paginado.

---

## Phase 5: User Story 3 - Filtrar e marcar todas como lidas (Priority: P2)

**Goal**: filtro "Todas / Não lidas" no endereço e "Marcar todas como lidas" na página.

**Independent Test**: com 5 não lidas, filtrar por não lidas, marcar todas e ver a lista vazia, a
confirmação e o sino zerado.

### Tests for User Story 3

- [ ] T041 [P] [US3] Ampliar `fs/paginas/notificacoes/Notificacoes.test.tsx`: `Filtros` "Mostrar" com "Todas" e "Não lidas (N)"; escolher "Não lidas" põe `?situacao=nao-lidas` e chama a API com `somenteNaoLidas=true`; o filtro continua ao recarregar; valor desconhecido em `situacao` é ignorado; "Marcar todas como lidas" só com não lidas, na linha dos filtros no desktop e ao lado do título no celular; ao concluir, "5 notificações marcadas como lidas." (ou "1 notificação marcada como lida.") em `role="status"`, lista recarregada, sino zerado e botão escondido; cliques repetidos não geram erro; se a próxima contagem devolve 1 (notificação que chegou durante a marcação), o sino volta a mostrar 1 e o botão reaparece

### Implementation for User Story 3

- [ ] T042 [US3] Em `fs/paginas/notificacoes/Notificacoes.tsx`: `useFiltroPagina(['nao-lidas'])` e `Filtros`; botão "Marcar todas como lidas" (secundário) com a regra de exibição do data-model ("contagem > 0 ou, com a contagem desconhecida, quando a página mostra alguma não lida"); confirmação, `recarregar()` da lista e `atualizarContagem()` (R8) (T041 verde)

**Checkpoint**: histórico completo com filtro e marcação em lote.

---

## Phase 6: User Story 4 - PF abre a nova cobrança direcionada a ela (Priority: P2)

**Goal**: a PF destinatária vê a cobrança direcionada pendente com o aviso e sem ação de pagar.

**Independent Test**: cobrança direcionada pendente aberta pela notificação mostra lojista, valor,
descrição e o aviso, sem botão de pagar; cobrança por link continua com o pagamento.

### Tests for User Story 4

- [ ] T043 [P] [US4] Ampliar os testes da página de cobrança em `fs/paginas/cobrancas/` (novo `CobrancaAguardandoAprovacao.test.tsx` e casos em `PagarCobranca.test.tsx`): direcionada `Pendente` com `destinatario.usuarioId` igual ao da sessão → título "Cobrança", selo "Pendente", "{lojista} cobra de você", valor, lojista, descrição, enviada em e o aviso `role="note"` com os textos do contrato, sem botão de pagar nem campos de cartão; direcionada paga ou cancelada → os casos de hoje; cobrança por link pendente → pagamento como hoje; lojista emissor → detalhe como hoje

### Implementation for User Story 4

- [ ] T044 [US4] Criar `fs/paginas/cobrancas/CobrancaAguardandoAprovacao.tsx` (reaproveitando `ResumoCobranca` e `SeloSituacao` onde servirem) e acrescentar o caso em `visao()` de `fs/paginas/cobrancas/Cobranca.tsx`, antes do pagamento, mantendo o `LayoutEtapas` da PF (R10) (T043 verde)

**Checkpoint**: nenhuma ação de pagar para cobrança direcionada (SC-007).

---

## Phase 7: User Story 5 - Estados vazio, de carregamento e de erro (Priority: P2)

**Goal**: mensagens próprias de vazio, carregando e erro no painel e na página; falha da contagem sem
interromper a página.

**Independent Test**: usuário sem notificações e API com erro: mensagens e "Tentar de novo".

### Tests for User Story 5

- [ ] T045 [P] [US5] Ampliar `fs/notificacoes/PainelNotificacoes.test.tsx`: "Carregando notificações…"; vazio "Nenhuma notificação por aqui" com "Avisos de transferências, cobranças e faturas aparecem aqui."; erro "Não foi possível carregar as notificações" com "Tentar de novo" que consulta de novo, sem afetar a página por trás
- [ ] T046 [P] [US5] Ampliar `fs/paginas/notificacoes/Notificacoes.test.tsx`: vazio de "Todas" ("Ainda não há notificações" e o texto dos 90 dias); vazio de "Não lidas" ("Nenhuma notificação não lida", "Você já viu tudo o que chegou." e botão "Ver todas", que tira o filtro); erro com `AvisoErro` e "Tentar de novo"; marcação de notificação que sumiu (404) abre o recurso mesmo assim e, ao voltar a `/notificacoes`, a lista é consultada de novo e não traz mais a notificação

### Implementation for User Story 5

- [ ] T047 [US5] Completar os estados em `fs/notificacoes/PainelNotificacoes.tsx` e `fs/paginas/notificacoes/Notificacoes.tsx` (vazio por filtro com a ação "Ver todas" via `vazio.acao` da `ListaPaginada`), com os textos do contrato (T045 e T046 verdes)

**Checkpoint**: todas as histórias funcionando; nenhum estado em branco.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [ ] T048 [P] Criar `e2e/notificacoes.spec.ts` (desktop e mobile, com `semViolacoesA11y` e `semRolagemHorizontal`): PF A transfere para PF B (`transferirPelaApi`); B vê o sino com 1 em até 30 s sem recarregar, abre o painel, clica na notificação, chega ao comprovante e o sino zera; PJ emite cobrança por link e uma PF com cartão paga (`emitirCobranca`, `pagarCobranca` de `e2e/apoioCartao.ts`); a PJ abre "Pagamento de cobrança aprovado" pelo painel, chega a `/c/{codigo}` e o sino diminui; "Ver todas", filtro "Não lidas" e "Marcar todas como lidas" na página
- [ ] T049 [P] Acrescentar ao teste de teclado (`e2e/teclado.spec.ts`) o caminho só por teclado: sino → painel → notificação; Esc devolve o foco; na página, filtros, paginação e "Marcar todas"
- [ ] T050 [P] Acrescentar ao teste de telemetria (`e2e/telemetria.spec.ts`) que a navegação por `/cobrancas/id/{id}` registra `/cobrancas/id/:id` e que nenhum atributo leva título ou mensagem de notificação
- [ ] T051 [P] Gerar as capturas das telas prontas (início PF e PJ com o painel aberto, `/notificacoes`, cobrança direcionada, em desktop e celular) com um `e2e/telasNotificacoes.spec.ts` no padrão de `e2e/telasCartao.spec.ts`, salvas em `docs/design/telas/` e ligá-las na seção da spec 029 em `docs/design/prototipo.md`; atualizar `docs/desenvolvimento.md` com as rotas novas
- [ ] T052 Verificação por mutação: quebrar, um de cada vez, a pausa com a aba oculta, o "99+", a navegação quando a marcação falha, o `replace` de `/cobrancas/id`, a sequência da fatura no destino e a ausência do botão de pagar na direcionada, e confirmar que algum teste falha
- [ ] T053 Executar `dotnet test --solution src/backend/Bank.slnx` e, em `front/`, `npm run lint`, `npm run typecheck`, `npm test`, `npm run build` e `npm run e2e`; tudo verde (SC-008)
- [ ] T054 Executar o [quickstart.md](quickstart.md) (cenários 2 a 7) com `docker compose up -d --build --wait` e atualizar os artefatos da spec que divergirem do código; a leitura com NVDA fica para o responsável se não puder ser feita aqui
- [ ] T055 Abrir o PR para `main` com `--assignee @me` e `Closes #72` na descrição; ao finalizar, marcar `[x]` na issue #72 os itens executados

---

## Dependencies & Execution Order

- **Setup** → **Foundational**: backend T004–T014 antes de T019 (os tipos regenerados precisam do
  acréscimo); testes antes da implementação em cada bloco
- **US1** depende da fundação; **US2** depende de US1 (o painel abre pelo `Sino`)
- **US3** depende de US2 (a página `/notificacoes`)
- **US4** depende só da fundação (tipos regenerados com `tipo` e `destinatario`) e pode correr em
  paralelo com US1–US3
- **US5** depende de US2 e US3; **Polish** por último

`fs/App.tsx` é alterado por T025, T038 e T039: em sequência. `fs/notificacoes/PainelNotificacoes.tsx` é
alterado por T037 e T047; `fs/paginas/notificacoes/Notificacoes.tsx` por T039, T042 e T047.

### Parallel Opportunities

- Fundação: T004–T009 (backend) e T015–T018 (frontend); T021–T024
- US1: T026–T028; US2: T031–T036; US4 inteira em paralelo com US1–US3
- Polish: T048–T051

```text
# Exemplo: testes da fundação do frontend
T015 fs/formatacao/data.test.ts | T016 fs/notificacoes/destino.test.ts | T017 useAtualizacaoAutomatica.test.ts | T018 ProvedorNotificacoes.test.tsx

# Exemplo: US2
T031 ItemNotificacao.test.tsx | T032 PainelNotificacoes.test.tsx | T033 CobrancaPorId.test.tsx | T034 Notificacoes.test.tsx
```

---

## Implementation Strategy

1. **MVP**: Setup + Foundational + US1 + US2 (sino, painel, abertura dos recursos e histórico)
2. **Incrementos**: US3 (filtro e marcar todas) → US4 (cobrança direcionada) → US5 (estados) → Polish
3. Um commit por fase, no mínimo; o PR fecha a issue #72
