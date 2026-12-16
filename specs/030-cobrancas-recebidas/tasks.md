---

description: "Lista de tarefas da feature 030-cobrancas-recebidas"
---

# Tasks: Cobranças recebidas pela PF: aprovar, recusar e expirar

**Input**: Design documents from `specs/030-cobrancas-recebidas/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII; spec FR-030). Todo comportamento novo tem o teste escrito antes
e falhando primeiro. Os testes existentes só mudam onde a spec muda o comportamento: texto de `cobranca-nao-pendente`,
menu da PF e tela da cobrança direcionada pendente.

**Organization**: uma fase por história, na ordem de prioridade da spec. Cada fase termina num commit verde.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `mco/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas/` |
| `mcoc/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas.Contratos/` |
| `mno/` | `back/src/Modulos/Notificacoes/Bank.Modulos.Notificacoes/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `front/` | `src/frontend/` |
| `fs/` | `src/frontend/src/` |
| `e2e/` | `src/frontend/e2e/` |

**Vocabulário**: `RecusadaEm` e `StatusCobranca.Recusada` são a recusa pela PF. `UltimaRecusaEm`,
`UltimaRecusaMotivo` e `RegistrarRecusa` são a recusa da bandeira, que mantém a cobrança pendente. Não misturar.

**Privacidade**: logs, métricas e telemetria só com ids; nunca nome, CPF, descrição ou texto de notificação. Textos de
tela exatamente como em [contracts/frontend.md](contracts/frontend.md).

---

## Phase 1: Setup

**Purpose**: base verde.

- [X] T001 Conferir com `git fetch` se a `main` avançou desde `06a2cc4` (o PR #102 corrige um teste instável do frontend) e, se sim, trazê-la para a branch `030-cobrancas-recebidas` antes de mexer em `src/`
- [X] T002 Rodar `dotnet test --solution src/backend/Bank.slnx` e, em `front/`, `npm run lint && npm run typecheck && npm test`, e registrar o resultado de partida, com o nome de qualquer teste que já falhe

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: prazo e situações na cobrança, situação efetiva em toda leitura e ação, contrato HTTP comum. Bloqueia
todas as histórias.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase estar verde.

### Testes primeiro

- [X] T003 [P] Em `ut/Domain/Cobrancas/CobrancaTests.cs`: direcionada emitida no dia 10 com prazo 7 tem `ValidaAte` no dia 17; sem prazo, 7 dias; por link, `ValidaAte` nulo; `ValidarPrazo` aceita 1 e 30 e recusa 0, 31 e negativo com "Informe um prazo de 1 a 30 dias."; `StatusEm` é `Pendente` no dia 17 e `Expirada` no dia 18; `StatusEm` de paga e cancelada não muda depois do prazo; por link nunca expira; `Cancelar` no dia 18 falha com `cobranca-nao-pendente` e não altera nada
- [X] T004 [P] Em `ut/Application/Cobrancas/CobrancasTests.cs`: emissão com `PrazoDias` nulo usa 7; fora de 1 a 30 dá erro no campo `prazoDias`, somado aos erros de valor, descrição e destinatário; `PrazoDias` sem destinatário dá "O prazo só vale para cobrança enviada a uma pessoa."; o dia da emissão é o de Brasília (22h de Brasília já é o dia seguinte em UTC)
- [X] T005 [P] Em `ut/Application/Cobrancas/AprovarCobrancaTests.cs`: aprovar no último dia às 23h de Brasília chama Cartões; no dia seguinte dá `cobranca-nao-pendente` sem chamar `AutorizarComCartaoDoTitularAsync`; pedido iniciado antes da meia-noite e bloqueio obtido depois ainda aprova (R3); reenvio com a mesma chave depois do prazo devolve o pagamento original
- [X] T006 [P] Em `it/CobrancasTests.cs`: `POST /api/v1/cobrancas` direcionada devolve `validaAte`; por link devolve `null`; 400 em `prazoDias` nos dois casos do contrato, e 400 em ProblemDetails, sem erro por campo, para `1.5` e `"abc"`; com relógio falso, `GET /{id}`, `/codigo/{codigo}` e `/minhas` mostram `Expirada` no dia seguinte ao prazo sem nenhuma rotina; `/minhas?status=Pendente` a exclui e `?status=Expirada` a inclui, com o `totalItens` certo; cancelar e aprovar a vencida dão 409 `cobranca-nao-pendente`
- [X] T007 [P] Criar `it/MigracaoCobrancasRecebidasTests.cs`, com o apoio de `it/Migracao/MigracoesDeTeste.cs`: num banco na migration `CobrancaDirecionada`, com uma direcionada pendente, uma direcionada cancelada e uma por link, aplicar `CobrancasRecebidas` deixa só a primeira com `valida_ate` = hoje em Brasília + 7
- [X] T008 [P] Em `it/RestricoesCartoesTests.cs` (onde já ficam as restrições de `cobrancas`): o banco recusa `Recusada` sem `recusada_em`, `Expirada` sem `expirada_em`, cobrança por link com `valida_ate` e direcionada pendente sem `valida_ate`
- [X] T009 [P] Em `it/ContratoHttpCobrancasTests.cs`: conferir que `prazoDias`, `validaAte` e `recusadaEm` são opcionais, sem remover nem alterar campo existente (as rotas novas entram em T026 e T034)

### Implementação

- [X] T010 Em `mco/Domain/Cobranca.cs`: `StatusCobranca` ganha `Recusada = 4` e `Expirada = 5`; propriedades `DateOnly? ValidaAte`, `DateTimeOffset? RecusadaEm` e `DateTimeOffset? ExpiradaEm`; constantes `PrazoPadraoDias = 7`, `PrazoMinimoDias = 1` e `PrazoMaximoDias = 30`; `ValidarPrazo`; `Emitir` recebe o dia de hoje e o prazo; `StatusEm(DateOnly hoje)`, com uma versão estática para quem lê só os dados; `Cancelar(agora, hoje)` usa a situação efetiva; ajustar os testes e apoios que chamam `Cobranca.Emitir` e `Cancelar` (`ut/Application/Cartoes/CartoesDeTeste.cs`, `ut/Application/Cobrancas/`, `ut/Mensageria/ContratoEventosTests.cs`, `it/BankApiFactory.cs` e os demais que o compilador apontar) (T003 verde)
- [X] T011 Em `mco/Domain/ErrosCobranca.cs`: `cobranca-nao-pendente` mantém o código e passa a ter detalhe "Esta cobrança não está mais pendente." e título "Cobrança não está mais pendente" (R11); ajustar os testes que comparam o texto antigo
- [X] T012 Em `mco/Infrastructure/Persistencia/`: mapear as três colunas em `Configuracoes/CobrancaConfiguracao.cs` com as restrições `ck_cobrancas_status`, `ck_cobrancas_recusada_coerente`, `ck_cobrancas_expirada_coerente` e `ck_cobrancas_validade` e o índice parcial `ix_cobrancas_a_expirar`, exatamente como em data-model.md §1; devolver as três colunas em `Sql/Consultas/BloquearCobranca.sql`
- [X] T013 Criar `mco/Infrastructure/Persistencia/Sql/Procedures/PreencherValidadeCobrancas.sql` (com cabeçalho da spec de origem, só direcionadas com `status = 'Pendente'`) e a migration `CobrancasRecebidas`: colunas, preenchimento, restrições e índice, nesta ordem; `Down` como em data-model.md (T007 e T008 verdes)
- [X] T014 Em `mco/Application/Abstracoes/ICobrancaConsultas.cs` e `mco/Infrastructure/Persistencia/CobrancaConsultas.cs`: `DadosCobranca` ganha `ValidaAte` e `RecusadaEm`, e `Status` passa a ser o efetivo no dia de Brasília (`CalendarioBrasilia` e `TimeProvider`); filtro `Pendente` exclui as vencidas e `Expirada` inclui as gravadas e as pendentes vencidas, num único método usado pelas listas
- [X] T015 Em `mco/Application/Cobrancas/`: `EmitirCobranca.cs` recebe `PrazoDias` e acumula os erros; `CancelarCobranca.cs` passa o dia; `ExecucaoPagamentoCobranca.cs` recebe o dia do pedido em `PassosPagamentoCobranca` e troca `Status != Pendente` por `StatusEm(dia)`; `AprovarCobranca.cs` e `PagarCobranca.cs` leem o relógio no início do caso de uso (T004 e T005 verdes)
- [X] T016 Em `mco/Endpoints/CobrancasEndpoints.cs`: `EmitirCobrancaRequisicao` ganha `int? PrazoDias = null`; `CobrancaResposta` ganha `DateOnly? ValidaAte` e `DateTimeOffset? RecusadaEm`, ao fim e opcionais; descrição de `EmitirCobranca` com o prazo (T006 verde)
- [X] T017 Com a API desta branch no Compose, regenerar `fs/api/schema.d.ts` com `npm run api:tipos` em `front/`
- [X] T018 [P] Em `fs/design/componentes/SeloSituacao.tsx`: `Recusada` (tom `erro`) e `Expirada` (tom `neutro`); em `fs/api/erros.ts`: novo texto de `cobranca-nao-pendente` e entradas de `sem-cartao-credito` e `cartao-vencido`; antes, os casos em `fs/api/errosCartao.test.ts`
- [X] T019 [P] Em `fs/testes/handlers.ts`: cobranças direcionadas nas cinco situações, com `validaAte` e `recusadaEm`, e o handler de `POST /cobrancas/{id}/aprovar`

**Checkpoint**: prazo emitido, respeitado e visível na API; cobrança por link inalterada.

---

## Phase 3: User Story 1 - PF confere e aprova a cobrança (Priority: P1) 🎯 MVP

**Goal**: a destinatária abre a cobrança, confere, escolhe as parcelas e aprova sem digitar o cartão.

**Independent Test**: com uma direcionada pendente emitida pela API, abrir pela notificação, escolher 3 parcelas,
confirmar e conferir comprovante, compra na fatura e notificação ao lojista.

### Tests for User Story 1

- [X] T020 [P] [US1] Criar `fs/paginas/cobrancas/AprovarCobranca.test.tsx`: mostra lojista, valor, descrição, "Vale até", bandeira e final do cartão e as parcelas; aprova em 3x enviando `parcelas` e `Idempotency-Key` e mostra o comprovante; clique duplo faz um envio; 503 e nova tentativa usam a mesma chave; 422 `limite-cartao-insuficiente` e `cartao-vencido` mostram o motivo e mantêm a ação; 404 do cartão e cartão `pendente-registro` trocam "Aprovar" pelo aviso; falha ao consultar o cartão dá "Tentar de novo"; 409 recarrega e mostra a situação atual
- [X] T021 [P] [US1] Criar `fs/paginas/cobrancas/CobrancaEncerrada.test.tsx` (textos de recusada, expirada e cancelada, sem ações) e, em `fs/paginas/cobrancas/CobrancaPorId.test.tsx`, o caso da destinatária chegar à aprovação pela notificação

### Implementation for User Story 1

- [X] T022 [US1] Em `fs/api/cliente.ts`: `aprovarCobranca(cobrancaId, parcelas, chave)`, com os erros esperados do contrato
- [X] T023 [US1] Criar `fs/paginas/cobrancas/AprovarCobranca.tsx` com `useOperacao`, `useConsulta` do cartão e das opções e `rotuloOpcao` de `PagarCobranca.tsx`; criar `fs/paginas/cobrancas/CobrancaEncerrada.tsx` (T020 e T021 verdes)
- [X] T024 [US1] Em `fs/paginas/cobrancas/Cobranca.tsx`: destinatária com pendente → `AprovarCobranca`; com recusada, expirada ou cancelada → `CobrancaEncerrada`; `Moldura` da direcionada com "Voltar ao início" → `/` (T030 troca pela lista, que ainda não existe aqui); remover `CobrancaAguardandoAprovacao.tsx` e o teste dele
- [X] T025 [US1] Criar `e2e/cobrancasRecebidas.spec.ts` com o fluxo de aprovação (desktop e mobile, `semViolacoesA11y`, `semRolagemHorizontal`): `emitirCobrancaDirecionada`, notificação da PF, aprovação em parcelas, comprovante e notificação à PJ; ajustar `e2e/telasNotificacoes.spec.ts`, que espera o aviso antigo

**Checkpoint**: a cobrança direcionada pode ser paga pela interface.

---

## Phase 4: User Story 2 - PF vê as cobranças recebidas (Priority: P1)

**Goal**: lista filtrável das recebidas, com acesso pelo Início e pelo menu do desktop.

**Independent Test**: com direcionadas a duas PFs em situações diferentes, cada uma vê só as próprias, filtra as
pendentes e abre uma delas.

### Tests for User Story 2

- [X] T026 [P] [US2] Criar `it/CobrancasRecebidasTests.cs`: ordem decrescente, paginação com 25 itens e `totalItens`; filtro por cada uma das cinco situações, com a vencida em `Expirada`; não traz as de outra PF nem as por link que o usuário pagou; 400 por campo em `status`, `pagina` e `tamanhoPagina`; 401 sem token; 403 para PJ; acrescentar a rota aos caminhos de `it/ContratoHttpCobrancasTests.cs`
- [X] T027 [P] [US2] Criar `fs/paginas/cobrancas/CobrancasRecebidas.test.tsx`: linhas com "vale até" e "expirou em"; filtro no endereço, mantido ao recarregar; link com `state.voltarPara` e volta com o filtro; os dois vazios; erro com "Tentar de novo"; PJ vê o aviso de área de Pessoa Física
- [X] T028 [P] [US2] Em `fs/paginas/Inicio.test.tsx`: bloco "Cobranças" da PF com 2, 1 e 0 pendentes, carregando e com erro, sempre com o link "Ver cobranças" (para `?situacao=pendentes` só quando há pendentes) e sem afetar saldo e movimentações; a PJ não o tem. Em `fs/App.test.tsx`: "Cobranças" no menu lateral da PF e barra inferior com exatamente 4 itens

### Implementation for User Story 2

- [X] T029 [US2] Criar `ListarCobrancasRecebidas` em `mco/Application/Cobrancas/`, `ListarDaDestinatariaAsync` em `ICobrancaConsultas.cs` e `CobrancaConsultas.cs`, `GET /recebidas` em `mco/Endpoints/CobrancasEndpoints.cs` (rota literal, políticas do pagador) e o registro em `mco/ModuloCobrancas.cs`; regenerar `fs/api/schema.d.ts` (T026 verde)
- [X] T030 [US2] Criar `fs/paginas/cobrancas/CobrancasRecebidas.tsx` com `useFiltroPagina`, `Filtros` e `ListaPaginada`; `listarCobrancasRecebidas` em `fs/api/cliente.ts`; handler em `fs/testes/handlers.ts`; rota `/cobrancas/recebidas` em `fs/App.tsx`; item da PF em `fs/design/componentes/Layout.tsx`, com `somenteDesktop`; em `fs/paginas/cobrancas/Cobranca.tsx`, trocar a volta da direcionada por "Voltar às cobranças" (`location.state.voltarPara` ou `/cobrancas/recebidas`); conferir `fs/design/componentes/Filtros.module.css` com 6 opções em 320 px (T027 verde)
- [X] T031 [US2] Criar `fs/paginas/cobrancas/BlocoCobrancas.tsx`, com consulta própria (`status=Pendente&tamanhoPagina=1`), e usá-lo em `fs/paginas/Inicio.tsx`, depois dos avisos e antes do saldo, com o link para `/cobrancas/recebidas?situacao=pendentes` quando há pendentes; acrescentar ao `e2e/cobrancasRecebidas.spec.ts` o caminho Início → lista → cobrança, em desktop e mobile (T028 verde)

**Checkpoint**: a PF encontra e paga a cobrança sem depender da notificação.

---

## Phase 5: User Story 3 - PF recusa a cobrança e a PJ é avisada (Priority: P1)

**Goal**: recusa definitiva, com aviso único ao lojista.

**Independent Test**: recusar uma pendente e conferir a situação dos dois lados, uma única notificação ao lojista e a
impossibilidade de aprovar depois.

### Tests for User Story 3

- [X] T032 [P] [US3] Em `ut/Domain/Cobrancas/CobrancaTests.cs` e novo `ut/Application/Cobrancas/RecusarCobrancaTests.cs`: recusa grava `Recusada` e `RecusadaEm` e gera um evento com o nome da destinatária; outra PF e cobrança por link dão `cobranca-nao-encontrada`; paga, recusada, cancelada e vencida dão `cobranca-nao-pendente`, sem evento; falha ao gravar desfaz a transação
- [X] T033 [P] [US3] Em `ut/Mensageria/ContratoEventosTests.cs` e novo `ut/Modulos/Notificacoes/LeitorEventoCobrancaTests.cs`: o exemplo de `cobranca.recusada` de contracts/eventos.md serializa e é lido; tipo, versão, JSON, campo obrigatório ausente e moeda diferente de `BRL` são inválidos. Em `ut/Domain/Notificacoes/NotificacaoClienteTests.cs`: título "Cobrança recusada", mensagem "{pessoa} recusou a sua cobrança de R$ {valor}." e nome ausente sem quebrar o texto
- [X] T034 [P] [US3] Criar `it/RecusaCobrancaTests.cs`: 200 com `recusadaEm`; 400 no id; 401; 403 para a PJ lojista e outra PJ; 404 para outra PF, por link e inexistente; 409 nas quatro situações encerradas; evento no outbox na mesma transação; com o Worker, uma única notificação ao lojista e nenhuma à PF, mesmo com a mensagem entregue duas vezes; contador `bank.cobrancas.recusadas`; a notificação aparece em menos de 1 minuto (SC-002, limite da espera do teste); acrescentar a rota aos caminhos de `it/ContratoHttpCobrancasTests.cs`
- [X] T035 [P] [US3] Em `fs/paginas/cobrancas/AprovarCobranca.test.tsx`: "Recusar cobrança" abre a confirmação; "Voltar" e Esc não chamam a API e devolvem o foco; "Recusar" mostra a situação, com foco no título; 409 recarrega; recusar está disponível sem cartão ativo e desabilitado durante a aprovação

### Implementation for User Story 3

- [X] T036 [US3] Criar `mcoc/CobrancaRecusadaV1.cs` e `mco/Domain/CobrancaRecusada.cs`; `Cobranca.Recusar`; conversão em `mco/Infrastructure/Persistencia/EventoIntegracaoCobranca.cs`; `mco/Application/Cobrancas/RecusarCobranca.cs` (relógio no início, nome por `IConsultasIdentidade`, bloqueio, gravação e evento na mesma transação); método no repositório para publicar o evento de uma cobrança já rastreada
- [X] T037 [US3] `POST /{cobrancaId}/recusar` em `mco/Endpoints/CobrancasEndpoints.cs`, registro em `mco/ModuloCobrancas.cs`, contador `bank.cobrancas.recusadas` em `mco/Application/Observabilidade/MetricasCobrancas.cs` e log só com o id; regenerar `fs/api/schema.d.ts` (T032 verde)
- [X] T038 [US3] Em `mno/`: tipo `CobrancaRecusada = 6` e fábrica em `Domain/`; `NotificarCobrancaRecusada` em `Application/Notificacoes/` com a abstração; `LeitorEventoCobranca`, manipulador, `notificacoes-cobrancas-recusadas` em `NomesConsumidores.cs` e `notificacoes.cobrancas-recusadas.fila` em `AssinaturasNotificacoes.cs`; registro em `ModuloNotificacoes.cs`; acrescentar a fila em `it/TopologiaTests.cs` e `ut/Mensageria/TopologiaMensageriaTests.cs` (T033 e T034 verdes)
- [X] T039 [US3] `recusarCobranca` em `fs/api/cliente.ts`, handler em `fs/testes/handlers.ts` e a recusa com `Confirmacao` e `useConfirmacao` em `fs/paginas/cobrancas/AprovarCobranca.tsx`; fluxo de recusa no `e2e/cobrancasRecebidas.spec.ts`, até a PJ abrir a notificação (T035 verde)

**Checkpoint**: histórias P1 completas.

---

## Phase 6: User Story 4 - PJ emite para uma PF e acompanha o resultado (Priority: P2)

**Goal**: emissão direcionada pela tela, situações novas para a PJ e aviso de cancelamento à PF.

**Independent Test**: emitir pela tela para uma PF com cartão, conferir destinatária e prazo no detalhe e acompanhar a
mudança de situação.

### Tests for User Story 4

- [X] T040 [P] [US4] Em `fs/paginas/cobrancas/NovaCobranca.test.tsx`: "Gerar um link" marcado e envio sem CPF nem prazo; "Enviar para uma pessoa" com CPF mascarado, prazo 7 e "Vale até" que acompanha o prazo; erros locais e da API (`destinatarioDocumento`, `prazoDias`) no campo, com foco no primeiro e os outros valores mantidos; trocar de opção preserva valor e descrição
- [X] T041 [P] [US4] Em `fs/paginas/cobrancas/Cobrancas.test.tsx` e `DetalheCobranca.test.tsx`: filtros "Recusadas" e "Expiradas"; linha com "para {nome}" e "vale até"; detalhe com destinatária, CPF mascarado, prazo e "Recusada em", sem "Link de pagamento"; texto próprio na confirmação do cancelamento; 409 com a cobrança recusada ou expirada; a cobrança por link continua igual
- [X] T042 [P] [US4] Em `ut/Mensageria/ContratoEventosTests.cs`, `ut/Modulos/Notificacoes/LeitorEventoCobrancaTests.cs` e `ut/Domain/Notificacoes/NotificacaoClienteTests.cs`: `cobranca.cancelada` com e sem `destinatarioUsuarioId` (omitido, não nulo) e a mensagem "{loja} cancelou a cobrança de R$ {valor}."
- [X] T043 [P] [US4] Em `it/NotificacoesCobrancaTests.cs`: cancelar a direcionada gera uma única `CobrancaCancelada` para a destinatária e nenhuma para a PJ; cancelar a por link publica o evento e não gera notificação; cancelamento rejeitado não publica

### Implementation for User Story 4

- [X] T044 [US4] Criar `mcoc/CobrancaCanceladaV1.cs` e `mco/Domain/CobrancaCancelada.cs`; `Cancelar` gera o evento; `mco/Application/Cobrancas/CancelarCobranca.cs` o publica na mesma transação, com o nome do lojista; conversão em `EventoIntegracaoCobranca.cs`
- [X] T045 [US4] Em `mno/`: tipo `CobrancaCancelada = 8`, fábrica, `NotificarCobrancaCancelada` (sem destinatária, `IgnorarSemDestinatario`), manipulador, consumidor `notificacoes-cobrancas-canceladas`, fila `notificacoes.cobrancas-canceladas.fila`, registro e testes de topologia (T042 e T043 verdes)
- [X] T046 [US4] Em `fs/paginas/cobrancas/NovaCobranca.tsx` e `fs/api/cliente.ts`: grupo "Como você quer cobrar?", campos de CPF e prazo e `emitirCobranca` com os campos opcionais; soma de dias sobre `hojeBrasilia()` em `fs/formatacao/dia.ts`, com teste de virada de mês e de ano (T040 verde)
- [X] T047 [US4] Em `fs/paginas/cobrancas/Cobrancas.tsx` e `DetalheCobranca.tsx`: filtros, linha, destinatária, prazo, anúncios, textos do cancelamento e os motivos de recusa da bandeira que faltam (T041 verde)
- [X] T048 [US4] No `e2e/cobrancasRecebidas.spec.ts`: PJ emite pela tela para o CPF da PF, acompanha até "Paga" e, em outra, cancela e a PF recebe "Cobrança cancelada"

**Checkpoint**: o fluxo inteiro funciona pela interface.

---

## Phase 7: User Story 5 - Cobrança não respondida expira (Priority: P2)

**Goal**: a rotina registra a expiração uma única vez e avisa o lojista.

**Independent Test**: com uma cobrança cujo prazo terminou, a aprovação é rejeitada, a situação é expirada para os
dois lados e o lojista tem uma única notificação.

### Tests for User Story 5

- [X] T049 [P] [US5] Em `ut/Domain/Cobrancas/CobrancaTests.cs` e novo `ut/Application/Cobrancas/ExpirarCobrancasTests.cs`: expira só a pendente vencida; no último dia não expira; encerrada e por link não mudam; roda em sábado, domingo e feriado; a falha de um item não impede os outros e conta em `bank.processamento.falhas` com `etapa=expiracao`; a segunda rodada não faz nada
- [X] T050 [P] [US5] Em `ut/Mensageria/ContratoEventosTests.cs`, `ut/Modulos/Notificacoes/LeitorEventoCobrancaTests.cs` e `ut/Domain/Notificacoes/NotificacaoClienteTests.cs`: `cobranca.expirada` com `validaAte` obrigatório e a mensagem "A sua cobrança de R$ {valor} para {pessoa} expirou sem resposta."
- [X] T051 [P] [US5] Criar `it/ExpiracaoCobrancasTests.cs`, com relógio falso: duas execuções simultâneas geram um evento e uma notificação; a PF não é notificada; cobrança vencida com a rotina parada expira na partida seguinte; paga, recusada e cancelada não mudam; `bank.cobrancas.expiradas` conta uma vez; com o intervalo padrão de `ProcessamentoDiario` (60 s), a próxima rodada depois da meia-noite de Brasília e a entrega cabem nos 15 minutos de SC-002

### Implementation for User Story 5

- [X] T052 [US5] Criar `mcoc/CobrancaExpiradaV1.cs`, `mco/Domain/CobrancaExpirada.cs`, `Cobranca.Expirar`, a seleção das vencidas em `CobrancaRepositorio.cs`, `mco/Application/Processamento/ExpirarCobrancas.cs` (uma transação por item, conferindo de novo com o bloqueio) e os contadores em `MetricasProcessamentoRecebiveis.cs`
- [X] T053 [US5] Criar `mco/Infrastructure/Processamento/ExpiracaoCobrancasHospedada.cs`, sobre `RotinaDiariaHospedada`, e registrá-la em `AddModuloCobrancasWorker` com `AddRotinaDiaria` (T049 verde)
- [X] T054 [US5] Em `mno/`: tipo `CobrancaExpirada = 7`, fábrica, `NotificarCobrancaExpirada`, manipulador, consumidor `notificacoes-cobrancas-expiradas`, fila `notificacoes.cobrancas-expiradas.fila`, registro e testes de topologia (T050 e T051 verdes)
- [X] T055 [US5] Em `e2e/apoioCartao.ts`: `expirarCobranca(cobrancaId)`, que antedata `valida_ate` em um dia no PostgreSQL do Compose, no molde de `prepararFatura`; no `e2e/cobrancasRecebidas.spec.ts`, a PF vê "Expirada" sem ações e a PJ recebe uma notificação

**Checkpoint**: todas as histórias funcionando.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [ ] T056 [P] Criar `it/ConcorrenciaCobrancaDirecionadaTests.cs` (SC-004), com a bandeira simulada lenta: aprovar × recusar, aprovar × cancelar, aprovar × expirar e recusar × cancelar terminam com uma situação, um evento de encerramento e, se a aprovação perder, nenhuma compra, parcela ou limite comprometido
- [ ] T057 [P] Em `it/DadosSensiveisMensageriaTests.cs` e `it/DadosSensiveisTelemetriaTests.cs`: os três eventos não levam documento, cartão nem descrição, e logs, traces e métricas não levam nome nem CPF
- [ ] T058 [P] Conferir em `arq/` que a lista de exceções continua vazia e que Notificações só usa `Bank.Modulos.Cobrancas.Contratos`
- [ ] T059 [P] Acrescentar em `e2e/teclado.spec.ts` a lista, a aprovação, a recusa e a nova cobrança só pelo teclado; em `e2e/responsividade.spec.ts`, nas larguras do projeto (320 a 1920 px): Início com o bloco, `/cobrancas/recebidas`, aprovação, confirmação da recusa, encerrada, nova cobrança com "Enviar para uma pessoa" e detalhe da direcionada, conferindo a seção "Layout por tela" de contracts/frontend.md
- [ ] T060 [P] Atualizar `docs/arquitetura.md` como no plano: descrição da PF no contexto, Cobranças na API, rotina de expiração e os três eventos no Worker, e fluxograma e três linhas na tabela de eventos
- [ ] T061 [P] Criar `e2e/telasCobrancasRecebidas.spec.ts` com as capturas (Início com o bloco, lista, aprovação, encerrada e nova cobrança, em desktop e celular) em `docs/design/telas/`; atualizar a captura 24; acrescentar a seção "Cobranças recebidas (spec 030)" em `docs/design/prototipo.md`, dizendo que esta spec não teve protótipo próprio; rotas novas em `docs/desenvolvimento.md`
- [ ] T062 Verificação por mutação: quebrar, um de cada vez, o limite do último dia em `StatusEm`, o filtro `Expirada`, o dia lido no início da aprovação, o 404 da recusa por outra PF, a conferência com bloqueio na expiração, a chave reaproveitada no 503 e o acesso à lista com erro no bloco do Início, e confirmar que algum teste falha em cada caso
- [ ] T063 Executar `dotnet test --solution src/backend/Bank.slnx` e, em `front/`, `npm run lint`, `npm run typecheck`, `npm test`, `npm run build` e `npm run e2e`; tudo verde (SC-007, SC-008)
- [ ] T064 Executar o [quickstart.md](quickstart.md) (cenários 2 a 8) com `docker compose up -d --build --wait` e atualizar os artefatos de `specs/030-cobrancas-recebidas/` que divergirem do código
- [ ] T065 Abrir o PR da branch `030-cobrancas-recebidas` para `main` com `--assignee @me`, corpo por `--body-file` em UTF-8 e `Closes #70`; marcar `[x]` na issue #70 só os itens executados

---

## Dependencies & Execution Order

- **Setup** → **Foundational** → histórias → **Polish**.
- **US1**: só da fundação. A cobrança de teste é emitida pela API.
- **US2**: backend independente de US1; T030 troca o destino da volta criado em T024.
- **US3**: a ação na tela (T039) depende de US1 (T023); o backend, só da fundação.
- **US4**: independente de US2. T045 reaproveita o `LeitorEventoCobranca` de T038.
- **US5**: T054 também reaproveita o de T038; o resto, só da fundação.

Arquivos alterados por mais de uma história, portanto em sequência: `Cobranca.cs`, `CobrancasEndpoints.cs`,
`ModuloCobrancas.cs`, `EventoIntegracaoCobranca.cs`, `AssinaturasNotificacoes.cs`, `ModuloNotificacoes.cs`,
`fs/api/cliente.ts`, `fs/testes/handlers.ts`, `AprovarCobranca.tsx` e `e2e/cobrancasRecebidas.spec.ts`. Os testes
[P] de histórias diferentes que tocam o mesmo arquivo também não rodam em paralelo entre si.

### Parallel Opportunities

- Fundação: T003 a T009; T018 e T019
- US1: T020 e T021 · US2: T026 a T028 · US3: T032 a T035 · US4: T040 a T043 · US5: T049 a T051
- Polish: T056 a T061

```text
# Exemplo: testes da US3
T032 domínio e caso de uso | T033 contrato e leitor do evento | T034 RecusaCobrancaTests.cs | T035 AprovarCobranca.test.tsx
```

---

## Implementation Strategy

1. **MVP**: Setup + Foundational + US1. A PF paga pela interface a cobrança que hoje só a API permite pagar.
2. **Incrementos**: US2 (lista) → US3 (recusa) → US4 (tela da PJ) → US5 (expiração) → Polish.
3. Um commit por fase, no mínimo, em Conventional Commits. Um único PR fecha a issue #70.

A regra do prazo já vale desde a fundação: uma cobrança vencida aparece como expirada e não pode ser aprovada. A US5
acrescenta o registro definitivo e o aviso à PJ.
