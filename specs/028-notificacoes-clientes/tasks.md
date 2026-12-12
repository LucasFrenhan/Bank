---

description: "Lista de tarefas da feature 028-notificacoes-clientes"
---

# Tasks: Notificações para clientes PF e PJ (backend)

**Input**: Design documents from `specs/028-notificacoes-clientes/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII). Todo comportamento novo tem o teste escrito
antes e falhando primeiro. Os testes existentes só mudam onde a spec muda o comportamento, por
exemplo a regra de acesso à cobrança direcionada e a resposta da cobrança com `tipo`.

**Organization**: uma fase por história, na ordem de prioridade da spec. Cada fase termina num
commit verde. As US1 + US2 juntas já entregam valor sozinhas (plan.md, "Ordem de implementação").

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `api/` | `back/src/Bank.Api/` |
| `mno/` | `back/src/Modulos/Notificacoes/Bank.Modulos.Notificacoes/` |
| `mco/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas/` |
| `mcoc/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas.Contratos/` |
| `mca/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes/` |
| `mcac/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes.Contratos/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |

**Convenção para migrations**: `dotnet ef migrations add <Nome> --project <projeto do módulo>
--startup-project back/src/Bank.Api --context <Modulo>DbContext --output-dir
Infrastructure/Persistencia/Migrations`, com a classe gerada `internal`. Conferir com
`dotnet ef migrations has-pending-model-changes`. Esta spec não tem preenchimento de dados nem SQL
de migration à mão.

**Textos e privacidade**: nenhum log, métrica ou texto de notificação leva documento, número de
conta ou de cartão (no máximo os 4 últimos dígitos). Logs e métricas também não levam nome nem
texto da notificação (FR-003, R12).

---

## Phase 1: Setup

**Purpose**: confirmar a base verde.

- [ ] T001 Rodar `dotnet test --solution src/backend/Bank.slnx` na branch `028-notificacoes-clientes` e registrar que tudo está verde
- [x] T002 Mover a issue #71 para "In progress" no projeto BANK com assignee `@me` (feito no início do specify)

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: entidade, tabela e repositório da notificação ao cliente (R1, R2, R10), sem rota nem
consumidor. Bloqueia todas as histórias.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase estar verde.

### Notificação ao cliente: testes primeiro

- [ ] T003 [P] Criar `ut/Domain/Notificacoes/NotificacaoClienteTests.cs`: uma fábrica por tipo de `TipoNotificacaoCliente` com título e mensagem da tabela do data-model §1 (valor `1.234,56` independente da cultura; data `dd/MM/yyyy`; mês da competência por extenso em português; nome da outra parte cortado em `TitularIdentidade.TamanhoMaximoNome` e, ausente, omitido: "Você recebeu R$ 150,00."); `RecursoTipo` e `RecursoId` corretos por tipo; título com "`varchar(80)`, não vazio" e mensagem com "`varchar(300)`, não vazia", sem estourar com nomes longos; nenhuma mensagem contém CPF, CNPJ ou 16 dígitos seguidos; `MarcarLida(agora)` preenche `LidaEm` e uma segunda chamada preserva a primeira data
- [ ] T004 [P] Acrescentar em `arq/IdentificadoresTipadosTests.cs` o `NotificacaoClienteId` (UUIDv7, como `NotificacaoAuditoriaId`)

### Notificação ao cliente: implementação

- [ ] T005 Criar `mno/Domain/NotificacaoClienteId.cs` (id tipado UUIDv7, no molde de `NotificacaoAuditoriaId`) e `mno/Domain/TipoNotificacaoCliente.cs` (`TransferenciaRecebida`, `PagamentoCobrancaAprovado`, `NovaCobranca`, `FaturaFechada`, `FaturaAVencer`)
- [ ] T006 Criar `mno/Domain/NotificacaoCliente.cs` com `Id`, `UsuarioId`, `Tipo`, `Titulo`, `Mensagem`, `RecursoTipo` (`transferencia`, `cobranca` ou `fatura`), `RecursoId`, `EventoId`, `CriadoEm`, `LidaEm?`; fábricas `TransferenciaRecebida`, `PagamentoCobrancaAprovado`, `NovaCobranca`, `FaturaFechada`, `FaturaAVencer` e `MarcarLida(agora)` (`LidaEm ??= agora`); extrair o formato de reais de `mno/Domain/NotificacaoAuditoria.cs` para `mno/Domain/FormatoTexto.cs`, usado pelas duas, sem mudar nenhum texto de auditoria (T003 verde)
- [ ] T007 Criar `mno/Infrastructure/Persistencia/Configuracoes/NotificacaoClienteConfiguracao.cs`: tabela `notificacoes_cliente`; `tipo varchar(30)` como texto; `titulo varchar(80) not null`; `mensagem varchar(300) not null`; `recurso_tipo varchar(20) not null`; `recurso_id uuid not null`; `evento_id uuid not null`; `criado_em timestamptz not null`; `lida_em timestamptz null`; índices "`ux_notificacoes_cliente_evento` único em `(evento_id, usuario_id, tipo)`", "`ix_notificacoes_cliente_usuario_criado` em `(usuario_id, criado_em DESC, id DESC)`", "`ix_notificacoes_cliente_nao_lidas` em `(usuario_id) WHERE lida_em IS NULL`" e "`ix_notificacoes_cliente_criado` em `(criado_em)`"; registrar `DbSet` e a conversão de `NotificacaoClienteId` em `mno/Infrastructure/Persistencia/NotificacoesDbContext.cs`
- [ ] T008 Gerar a migration `NotificacoesCliente` de Notificações e acrescentar em `it/MigracaoBancoTests.cs` a checagem da tabela e dos quatro índices
- [ ] T009 Criar `mno/Application/Abstracoes/INotificacoesCliente.cs` (`ExisteAsync(eventoId, usuarioId, tipo)`, `AdicionarAsync(notificacao)`) e `mno/Infrastructure/Persistencia/NotificacoesClienteRepositorio.cs`, que participa da unidade de trabalho do consumidor sem abrir transação própria (como `NotificacoesAuditoriaRepositorio`); registrar em `mno/ModuloNotificacoes.cs`
- [ ] T010 Criar `mno/Infrastructure/Retencao/NotificacoesOptions.cs` (`RetencaoDias` = 90, `IntervaloLimpeza` = 1 h, validados no arranque: `RetencaoDias` ≥ 1, intervalo > 0) com testes em `ut/Application/Notificacoes/NotificacoesOptionsTests.cs`, e acrescentar em `mno/Application/Observabilidade/MetricasNotificacoes.cs` os contadores `bank.notificacoes.cliente.criadas` (tag `tipo`), `bank.notificacoes.cliente.ignoradas` (tag `motivo`: `reentrega` ou `sem-destinatario`) e `bank.notificacoes.cliente.removidas`, sem mudar `bank.notificacoes.enviadas`
- [ ] T011 Rodar a suíte completa do backend (nenhuma mudança visível esperada); commitar ("feat(notificacoes): modelo da notificação ao cliente (spec 028)")

**Checkpoint**: tabela e repositório prontos; nada exposto ainda.

---

## Phase 3: User Story 1 - Ver e marcar as próprias notificações (Priority: P1) 🎯 MVP

**Goal**: o usuário lista, conta e marca as próprias notificações, sem alcançar as de outro
(FR-016 a FR-021, filtro de retenção do FR-022, SC-002, SC-004).

**Independent Test**: com notificações gravadas direto no banco para dois usuários, cada um lista,
conta e marca as próprias e não alcança as do outro (quickstart §2, passos 3 a 8).

### Testes da US1

- [ ] T012 [P] [US1] Criar `ut/Application/Notificacoes/CaixaNotificacoesTests.cs`: `ListarNotificacoes` valida `pagina`, `tamanhoPagina` (padrão 20, de 1 a 100, via `Entradas`) e `somenteNaoLidas` (`true`/`false`; outro valor → erro de validação no campo `somenteNaoLidas`); `MarcarLida` com id inválido → erro no campo `notificacaoId`; id de outro usuário ou inexistente → `notificacao-nao-encontrada`; corte da retenção = `agora − RetencaoDias`
- [ ] T013 [P] [US1] Criar `it/NotificacoesClienteTests.cs` com os cenários da US1 pela API: 25 notificações, 5 não lidas → a primeira página com 20 vem em ordem decrescente de `criadoEm` e depois de `notificacaoId`, com `totalItens = 25`; `somenteNaoLidas=true` → 5; contagem → 5; marcar uma → `lidaEm` preenchido e contagem 4; repetir → mesma `lidaEm`; marcar todas → `marcadas = 4`, contagem 0 e notificações de outro usuário intactas; repetir → `marcadas = 0`; marcar a de outro usuário → `404 notificacao-nao-encontrada`, igual ao id inexistente; página além do fim → lista vazia com o total certo; `tamanhoPagina` 0 e 101 → `400`; sem token e com token inválido → `401` nas quatro rotas, no formato `ProblemDetails`; notificação com 91 dias fora da lista, da contagem e do "marcar" (`404`)
- [ ] T014 [P] [US1] Criar `it/Contratos/openapi-notificacoes.main.json` a partir do contracts/bank-api.md §1 e `it/ContratoHttpNotificacoesTests.cs`, no molde de `it/ContratoHttpCobrancasTests.cs`

### Implementação da US1

- [ ] T015 [US1] Criar `mno/Application/Abstracoes/ICaixaNotificacoes.cs` e `mno/Infrastructure/Persistencia/CaixaNotificacoesConsultas.cs`: listagem paginada e total (`AsNoTracking`, filtro por `usuario_id` e `criado_em >= corte`), contagem de não lidas, busca de uma notificação do usuário para marcar, e "marcar todas" com `ExecuteUpdateAsync` (`SET lida_em = @agora WHERE usuario_id = @u AND lida_em IS NULL AND criado_em >= @corte`), devolvendo a quantidade (R9)
- [ ] T016 [US1] Criar `mno/Application/Caixa/ListarNotificacoes.cs`, `ContarNaoLidas.cs`, `MarcarLida.cs` e `MarcarTodasLidas.cs`, e `mno/Application/Caixa/ErrosNotificacoes.cs` (`notificacao-nao-encontrada`, `TipoErro.NaoEncontrado`, com `TitulosProblema`) (T012 verde)
- [ ] T017 [US1] Criar `mno/Endpoints/NotificacoesEndpoints.cs` com `GET /api/notificacoes`, `GET /api/notificacoes/nao-lidas/contagem`, `POST /api/notificacoes/{notificacaoId}/lida` e `POST /api/notificacoes/lidas`, todas com `PoliticasIdentidade.UsuarioAutenticado` e as respostas do contracts/bank-api.md §1 (`itens`, `paginaAtual`, `tamanhoPagina`, `totalItens`; `naoLidas`; `marcadas`); criar `MapModuloNotificacoes` em `mno/ModuloNotificacoes.cs` (removendo a nota "Sem rotas"), com os casos de uso registrados no `AddModuloNotificacoesApi`, e chamar `rotas.MapModuloNotificacoes()` em `api/Modulos/RegistroModulos.cs`
- [ ] T018 [US1] Conferir `arq/Modulos/PontoDeRegistroTests.cs` e `arq/Modulos/RegistroModuloTests.cs` com o módulo agora tendo rotas, e `it/OpenApiTests.cs` com as quatro rotas novas (T013 e T014 verdes)
- [ ] T019 [US1] Criar `it/DesempenhoNotificacoesTests.cs`: com 10.000 notificações de um usuário (metade não lidas), a contagem e a primeira página respondem em menos de 1 s, com alvo interno de 200 ms no banco (SC-004, R10)
- [ ] T020 [US1] Rodar a suíte; commitar ("feat(notificacoes): consulta e leitura das notificações do cliente (spec 028)")

**Checkpoint**: API da caixa de notificações pronta, ainda sem gatilhos.

---

## Phase 4: User Story 2 - Ser avisado ao receber uma transferência (Priority: P1)

**Goal**: `transferencia.concluida` gera `TransferenciaRecebida` só para o recebedor (FR-005 a
FR-007, FR-013 a FR-015, SC-001).

**Independent Test**: concluir uma transferência e verificar exatamente uma notificação nova para
o recebedor e nenhuma para o pagador, mesmo com reentrega (quickstart §2, passos 1 e 2).

### Testes da US2

- [ ] T021 [P] [US2] Acrescentar em `ut/Application/Notificacoes/NotificarTransferenciaConcluidaTests.cs`: grava `TransferenciaRecebida` para o recebedor com o nome do pagador e o valor; nada de cliente para o pagador; auditoria já existente e cliente ausente → grava só a do cliente; cliente já existente e auditoria ausente → grava só a auditoria; as duas existentes → nada e `ignoradas{motivo=reentrega}`; destinatário inexistente em Identidade → exceção, sem gravar nada; os textos de auditoria continuam idênticos aos de hoje
- [ ] T022 [P] [US2] Criar `it/NotificacoesClienteGatilhosTests.cs`: transferência real de Ana para Bruno consumida pelo Worker → Bruno com uma `TransferenciaRecebida` visível em `GET /api/notificacoes` em até 1 minuto (SC-003), Ana sem nenhuma; reentrega do mesmo evento → nada novo (SC-001); as duas notificações de auditoria gravadas como antes (FR-014)

### Implementação da US2

- [ ] T023 [US2] Alterar `mno/Application/Notificacoes/NotificarTransferenciaConcluida.cs`: injetar `INotificacoesCliente`; separar a 2ª camada de idempotência por tipo de registro (auditoria pelo `ExistemParaEventoAsync` atual; cliente por `ExisteAsync(evento, recebedor, TransferenciaRecebida)`); gravar as duas na mesma transação do consumidor; métrica `criadas{tipo}` e log com `EventId` na faixa 5120–5139, sem nome nem texto (T021 verde)
- [ ] T024 [US2] Conferir `ut/Modulos/Notificacoes/ManipuladoresDeEventosTests.cs` e `it/ConsumoIdempotenteTests.cs` com o consumidor `notificacoes-transferencias` gravando os dois registros (T022 verde)
- [ ] T025 [US2] Rodar a suíte; commitar ("feat(notificacoes): notificação de transferência recebida (spec 028)")

**Checkpoint**: US1 + US2 entregáveis juntas (MVP).

---

## Phase 5: User Story 3 - Lojista avisado do pagamento da cobrança (Priority: P2)

**Goal**: `cobranca.paga` gera `PagamentoCobrancaAprovado` só para o lojista (FR-008).

**Independent Test**: pagar uma cobrança e verificar uma única notificação para o lojista, mesmo
com reentrega (quickstart §3, passo 8).

### Testes da US3

- [ ] T026 [P] [US3] Acrescentar em `ut/Application/Notificacoes/NotificarCobrancaPagaTests.cs` os mesmos casos do T021 para `PagamentoCobrancaAprovado` ("A sua cobrança de R$ 89,90 foi paga.", recurso `cobranca`): nada de cliente para o pagador; idempotência separada por tipo de registro; auditoria idêntica à de hoje
- [ ] T027 [P] [US3] Acrescentar em `it/NotificacoesCobrancaTests.cs`: pagamento real pelo link → uma `PagamentoCobrancaAprovado` para o lojista, nenhuma notificação de cliente para o pagador; reentrega → nada novo; auditoria igual

### Implementação da US3

- [ ] T028 [US3] Alterar `mno/Application/Notificacoes/NotificarCobrancaPaga.cs` como no T023, para o lojista (T026 e T027 verdes)
- [ ] T029 [US3] Rodar a suíte; commitar ("feat(notificacoes): notificação de pagamento de cobrança ao lojista (spec 028)")

**Checkpoint**: os dois eventos existentes geram notificação ao cliente.

---

## Phase 6: User Story 4 - Titular avisado da fatura fechada e do vencimento próximo (Priority: P2)

**Goal**: Cartões publica `cartoes.fatura-liberada` e `cartoes.lembrete-vencimento-gerado`, e Notificações
grava `FaturaFechada` e `FaturaAVencer` para o titular (FR-009 a FR-012, SC-006).

**Independent Test**: rodar a rotina diária num dia em que uma fatura fecha e, depois, num dia
dentro da antecedência do vencimento, e verificar uma notificação de cada tipo (quickstart §4).

### Cartões: testes primeiro

- [ ] T030 [P] [US4] Acrescentar em `ut/Mensageria/ContratoEventosTests.cs`: `FaturaLiberadaV1` e `LembreteVencimentoGeradoV1` serializam com os campos e a ordem do contracts/eventos.md §2 e §3 (`competencia` "`yyyy-MM`", `moeda` "`BRL`", `vencimento` "`yyyy-MM-dd`"), rejeitam `ultimosDigitosCartao` que não tenha exatamente 4 dígitos e passam na conformidade de schema
- [ ] T031 [P] [US4] Acrescentar em `ut/Domain/Cartoes/FaturaTests.cs`: `MarcarLembreteVencimento(agora)` preenche `LembreteVencimentoEm` uma vez só (`??=`) e só em fatura liberada e não paga
- [ ] T032 [P] [US4] Acrescentar em `ut/Application/Cartoes/ProcessarCartoesDoDiaTests.cs`: liberar uma fatura com `Total > 0` grava um `cartoes.fatura-liberada` na mesma unidade de trabalho; fatura encerrada → nenhum evento; lembrete para fatura liberada e não paga com `vencimento − hoje` de 3, 2, 1 e 0 dias; nenhum lembrete com 4 dias, já paga, já avisada ou vencida (`vencimento < hoje`); fatura liberada já dentro da janela → os dois eventos na mesma rodada; segunda rodada no mesmo dia e no dia seguinte → nenhum lembrete novo; só faturas com lembrete pendente já tiram a rotina do "nada a fazer"; `AntecedenciaLembreteDias` configurado em 5 muda a janela
- [ ] T033 [P] [US4] Acrescentar em `ut/Application/Cartoes/CartoesOptionsTests.cs`: `AntecedenciaLembreteDias` com padrão 3 e válido de 1 a 10

### Cartões: implementação

- [ ] T034 [US4] Criar `mcac/FaturaLiberadaV1.cs` e `mcac/LembreteVencimentoGeradoV1.cs` (públicos, no molde de `mcoc/CobrancaPagaV1.cs`: `Tipo` = "`cartoes.fatura-liberada`" / "`cartoes.lembrete-vencimento-gerado`", `VersaoAtual` = 1, `TipoEventoValor` = "`FaturaLiberada`" / "`LembreteVencimentoGerado`", `Json`, `Serializar()`; campos `eventoId`, `tipoEvento`, `versao`, `faturaId`, `cartaoId`, `titularUsuarioId`, `ultimosDigitosCartao`, `competencia`, `valor`, `moeda` ("`BRL`"), `vencimento`, `ocorridoEm`) (T030 verde)
- [ ] T035 [US4] Alterar `mca/Domain/Fatura.cs` (`LembreteVencimentoEm?`, `MarcarLembreteVencimento`), `mca/Infrastructure/Persistencia/Configuracoes/FaturaConfiguracao.cs` (coluna `lembrete_vencimento_em timestamptz null`; índice "`ix_faturas_lembrete_pendente` em `(vencimento) WHERE liberada_em IS NOT NULL AND paga_em IS NULL AND lembrete_vencimento_em IS NULL`") e gerar a migration `LembreteVencimento` de Cartões, com checagem em `it/MigracaoBancoTests.cs` (T031 verde)
- [ ] T036 [US4] Alterar `mca/Application/Cartoes/CartoesOptions.cs` com `AntecedenciaLembreteDias` (padrão 3, de 1 a 10) (T033 verde)
- [ ] T037 [US4] Acrescentar em `mca/Application/Abstracoes/IFaturaRepositorio.cs` e `mca/Infrastructure/Persistencia/FaturaRepositorio.cs` `ListarCartoesComLembreteAEnviarAsync(hoje, antecedencia)` e `ListarLembretesAEnviarAsync(cartaoId, hoje, antecedencia)`, com a seleção do data-model §3 (liberada e não paga, `vencimento >= hoje`, `vencimento − hoje <= antecedencia`, `lembrete_vencimento_em IS NULL`)
- [ ] T038 [US4] Alterar `mca/Application/Processamento/ProcessarCartoesDoDia.cs`: gravar `FaturaLiberadaV1` logo depois de `fatura.Liberar(...)` em `LancarELiberarAsync`, com o titular (`cartao.UsuarioId`) e os 4 últimos dígitos (`cartao.UltimosDigitos`); nova etapa `AvisarVencimentoProximoAsync`, depois da liberação e antes da inadimplência, no molde de `AvisarInadimplenciaAsync` (cartão bloqueado, `MarcarLembreteVencimento` e `LembreteVencimentoGeradoV1` na mesma transação, falha registrada sem parar as outras); a lista de cartões com lembrete pendente entra na checagem de "nada a fazer"; `LembretesEnviados` no `ResumoProcessamentoCartoes`; contador `bank.cartoes.lembretes-vencimento` em `mca/Application/Observabilidade/MetricasProcessamentoCartoes.cs` (T032 verde)

### Notificações: testes primeiro

- [ ] T039 [P] [US4] Criar `ut/Modulos/Notificacoes/LeitorFaturaLiberadaTests.cs` e `LeitorLembreteVencimentoTests.cs` no molde de `LeitorCobrancaPagaTests.cs`: tipo diferente, versão não suportada, JSON inválido, cada campo obrigatório ausente (inclusive `moeda`) e `moeda` diferente de "`BRL`" → inválida; mensagem válida → conteúdo tipado
- [ ] T040 [P] [US4] Criar `ut/Application/Notificacoes/NotificarFaturaTests.cs`: `FaturaFechada` e `FaturaAVencer` para o titular com valor, vencimento e final do cartão; reentrega → nada e `ignoradas{motivo=reentrega}`; titular inexistente → exceção
- [ ] T041 [P] [US4] Acrescentar em `it/ProcessamentoDiarioTests.cs` (relógio ajustável, Worker de teste): fechamento de uma fatura com valor → `FaturaFechada` para o titular; fatura encerrada e fatura paga antecipadamente → nenhuma; a 3 dias do vencimento → um `FaturaAVencer`; rotina repetida no mesmo dia e no seguinte → um só; fatura paga antes da janela → nenhum lembrete; fatura liberada já dentro da janela → as duas notificações; consumo de Notificações parado → a rotina conclui igual (SC-005)
- [ ] T042 [P] [US4] Acrescentar em `it/TopologiaTests.cs` as filas `notificacoes.faturas-liberadas.fila` e `notificacoes.lembretes-vencimento.fila`, com filas de espera e DLQ

### Notificações: implementação

- [ ] T043 [US4] Criar `mno/Infrastructure/Mensageria/LeitorFaturaLiberada.cs` e `LeitorLembreteVencimento.cs` (no molde de `LeitorCobrancaPaga`) e o conteúdo tipado em `mno/Application/Abstracoes/INotificadorFatura.cs` (T039 verde)
- [ ] T044 [US4] Criar `mno/Application/Notificacoes/NotificarFaturaLiberada.cs` e `NotificarFaturaAVencer.cs` (verificação do titular em Identidade, 2ª camada de idempotência, gravação, métrica e log) (T040 verde)
- [ ] T045 [US4] Criar `mno/Infrastructure/Mensageria/ManipuladorFaturaLiberada.cs` e `ManipuladorLembreteVencimento.cs`; acrescentar em `NomesConsumidores.cs` `notificacoes-faturas-liberadas` e `notificacoes-lembretes-vencimento`, e em `AssinaturasNotificacoes.cs` as assinaturas do contracts/eventos.md §5 (`ComFilasEspera: true`); registrar em `AddModuloNotificacoesWorker` (T041 e T042 verdes)
- [ ] T046 [US4] Rodar a suíte; commitar ("feat(cartoes,notificacoes): notificações de fatura fechada e de vencimento próximo (spec 028)")

**Checkpoint**: os quatro gatilhos da issue com evento próprio estão funcionando.

---

## Phase 7: User Story 5 - PF avisada de nova cobrança emitida para ela (Priority: P3)

**Goal**: a cobrança direcionada: emissão para uma PF com cartão ativo, acesso só do lojista e da
destinatária, notificação `NovaCobranca` e aprovação com o cartão da própria PF (FR-025 a FR-032).

**Independent Test**: emitir uma cobrança para uma PF com cartão e verificar uma única notificação
para ela; emitir para uma PF sem cartão e verificar a rejeição; aprovar com o cartão dela
(quickstart §3).

### Emissão e acesso: testes primeiro

- [ ] T047 [P] [US5] Acrescentar em `ut/Domain/Cobrancas/CobrancaTests.cs`: `Emitir` com destinatário → `Direcionada` e evento de domínio `CobrancaEmitida` com o destinatário; sem destinatário → por link, com `CobrancaEmitida` sem destinatário; `PodeSerVistaPor`: por link → qualquer usuário; direcionada → só o lojista e o destinatário; `MarcarPaga` numa direcionada com pagador diferente do destinatário → `ArgumentException`
- [ ] T048 [P] [US5] Acrescentar em `ut/Application/Cobrancas/CobrancasTests.cs`: `destinatarioDocumento` ausente → emissão como hoje; inválido → erro no campo (mensagem de `NormalizarDocumento`); sem usuário → "Nenhum cliente encontrado com este CPF."; PJ → "A cobrança direcionada só pode ser emitida para pessoa física."; PF sem cartão ativo → "Este cliente não tem cartão de crédito ativo."; erros somados aos de `valor` e `descricao`; nada gravado com erro; consulta por id, por código e pagamento por link de direcionada por terceiro → `cobranca-nao-encontrada`; pagamento por link pela destinatária → `cobranca-direcionada`
- [ ] T049 [P] [US5] Acrescentar em `ut/Mensageria/ContratoEventosTests.cs`: `CobrancaEmitidaV1` com os campos e a ordem do contracts/eventos.md §1, com `moeda` = "`BRL`" e `destinatarioUsuarioId` omitido quando nulo, passando na conformidade de schema
- [ ] T050 [P] [US5] Criar `ut/Application/Cartoes/ConsultasCartoesTests.cs`: `PossuiCartaoAtivoAsync` → verdadeiro só com cartão `Ativo` e dentro da validade no dia de Brasília; falso sem cartão, `PendenteRegistro` ou vencido
- [ ] T051 [P] [US5] Acrescentar em `it/CobrancasTests.cs`: os cenários 1 a 6 da US5 pela API (emissão direcionada com `tipo = direcionada` e `destinatario` com documento mascarado; as três rejeições com `400` em `destinatarioDocumento` e nenhuma cobrança criada; por link com `tipo = link` e `destinatario = null`; terceiro com `404` em `GET /{id}`, `GET /codigo/{codigo}` e `POST /pagar`; destinatária com `409 cobranca-direcionada` em `/pagar`); `/minhas` do lojista com `tipo` e `destinatario`
- [ ] T052 [P] [US5] Acrescentar em `it/NotificacoesClienteGatilhosTests.cs`: emissão direcionada consumida → uma `NovaCobranca` para a destinatária com o nome da loja e o valor; reentrega → nada novo; cobrança por link → nenhuma notificação e `ignoradas{motivo=sem-destinatario}`; `it/TopologiaTests.cs` com `notificacoes.cobrancas-emitidas.fila`

### Emissão e acesso: implementação

- [ ] T053 [US5] Acrescentar `PossuiCartaoAtivoAsync(UsuarioId, CancellationToken)` em `mcac/IConsultasCartoes.cs` e implementar em `mca/Application/Cartoes/ConsultasCartoes.cs` (leitura sem rastreamento: `Estado == Ativo` e validade não vencida no dia de Brasília); atualizar a versão do contrato para 1.3.0 nos comentários (T050 verde)
- [ ] T054 [US5] Criar `mcoc/CobrancaEmitidaV1.cs` (público, no molde de `CobrancaPagaV1`: `Tipo` = "`cobranca.emitida`", `VersaoAtual` = 1, `TipoEventoValor` = "`CobrancaEmitida`"; campos `eventoId`, `tipoEvento`, `versao`, `cobrancaId`, `lojistaUsuarioId`, `lojistaNome`, `destinatarioUsuarioId`, `valor`, `moeda` ("`BRL`"), `ocorridoEm`; `destinatarioUsuarioId` com `JsonIgnore(WhenWritingNull)`) (T049 verde)
- [ ] T055 [US5] Alterar `mco/Domain/Cobranca.cs`: `DestinatarioUsuarioId?` (imutável), `Direcionada`, `PodeSerVistaPor`, `Emitir(..., destinatario?, lojistaNome)` gerando o evento de domínio `CobrancaEmitida` (criar `mco/Domain/CobrancaEmitida.cs`) e a checagem do pagador em `MarcarPaga`; acrescentar `CobrancaDirecionada` (`cobranca-direcionada`, `TipoErro.Conflito`, "Esta cobrança deve ser aprovada com o seu cartão, pela aprovação da compra.") em `mco/Domain/ErrosCobranca.cs`, com título (T047 verde)
- [ ] T056 [US5] Alterar `mco/Infrastructure/Persistencia/Configuracoes/CobrancaConfiguracao.cs` (coluna `destinatario_usuario_id uuid null`; índice "`ix_cobrancas_destinatario` em `(destinatario_usuario_id, criado_em DESC) WHERE destinatario_usuario_id IS NOT NULL`"), `mco/Infrastructure/Persistencia/EventoIntegracaoCobranca.cs` (conversão de `CobrancaEmitida`) e o despacho dos eventos de domínio na unidade de trabalho; gerar a migration `CobrancaDirecionada` de Cobranças, com checagem em `it/MigracaoBancoTests.cs`
- [ ] T057 [US5] Alterar `mco/Application/Cobrancas/EmitirCobranca.cs` (comando com `DestinatarioDocumento`; validação do R5 com `IConsultasIdentidade` e `IConsultasCartoes.PossuiCartaoAtivoAsync`, somando os erros; nome do lojista por `ObterTitularAsync` para o evento), `ConsultarCobranca.cs`, `ConsultarCobrancaPorCodigo.cs` e `PagarCobranca.cs` (regra do R6 com `PodeSerVistaPor`: 404 para terceiros; 409 para a destinatária em `/pagar`) (T048 verde)
- [ ] T058 [US5] Alterar `mco/Application/Cobrancas/DetalheCobranca.cs`, `mco/Infrastructure/Persistencia/CobrancaConsultas.cs` e `mco/Endpoints/CobrancasEndpoints.cs`: `EmitirCobrancaRequisicao` com `DestinatarioDocumento`; `CobrancaResposta` com `Tipo` (`link` ou `direcionada`) e `Destinatario` (`usuarioId`, `nome` e o `documento` de `OcultarDocumento`, nulo na por link) para emissão, consulta por id, por código e `/minhas`; `ProducesProblem(409)` em `/pagar` (T051 verde)
- [ ] T059 [US5] Criar `mno/Infrastructure/Mensageria/LeitorCobrancaEmitida.cs` (com testes em `ut/Modulos/Notificacoes/LeitorCobrancaEmitidaTests.cs` escritos antes, nos casos do T039, inclusive `moeda`), `mno/Application/Notificacoes/NotificarCobrancaEmitida.cs` (sem destinatário → só a métrica `sem-destinatario`; com destinatário → `NovaCobranca`), com testes em `ut/Application/Notificacoes/NotificarCobrancaEmitidaTests.cs` escritos antes (com destinatário grava `NovaCobranca` com o nome da loja e o valor; sem destinatário não grava e registra `ignoradas{motivo=sem-destinatario}`; reentrega não grava e registra `ignoradas{motivo=reentrega}`; destinatário inexistente em Identidade lança exceção), `ManipuladorCobrancaEmitida.cs`, o consumidor `notificacoes-cobrancas-emitidas` em `NomesConsumidores.cs` e a assinatura em `AssinaturasNotificacoes.cs`; registrar no Worker (T052 verde)
- [ ] T060 [US5] Atualizar `it/Contratos/openapi-cobrancas.main.json` só com acréscimos e conferir `it/ContratoHttpCobrancasTests.cs`; rodar a suíte; commitar ("feat(cobrancas,notificacoes): cobrança direcionada e notificação de nova cobrança (spec 028)")

### Aprovação: testes primeiro

- [ ] T061 [P] [US5] Acrescentar em `ut/Application/Cartoes/PagamentosCartoesTests.cs`: `AutorizarComCartaoDoTitularAsync` sem cartão → recusa `SemCartao` sem chamar a bandeira; `PendenteRegistro` → `CartaoPendenteRegistro`; vencido → `CartaoVencido`; cartão ativo → número e validade recuperados por `IDadosCartao.Recuperar` e o mesmo pedido à bandeira de `AutorizarAsync` (total com juros, parcelas, estabelecimento), com compra, parcelas e `cartoes.compra-registrada` na unidade de trabalho; sem unidade iniciada → `InvalidOperationException`; `ObterAprovadoDoTitularPorChaveAsync` com `DadosConferem = true`
- [ ] T062 [P] [US5] Acrescentar em `ut/Application/Cartoes/ErrosCartoesTests.cs`: `ErrosCartoes.De(SemCartao)` → `sem-cartao-credito` e `De(CartaoVencido)` → `cartao-vencido`, ambos `RegraDeNegocio`, com título
- [ ] T063 [P] [US5] Criar `ut/Application/Cobrancas/AprovarCobrancaTests.cs`: chave ausente ou inválida e `parcelas` fora das regras da spec 026 → erros por campo; cobrança inexistente, por link ou de outra destinatária → `cobranca-nao-encontrada`; não pendente → `cobranca-nao-pendente`; recusa → `ultimaRecusa` gravada e cobrança `Pendente`; aprovada → `Paga` com a destinatária como pagadora e `cobranca.paga` gravado; mesma chave com as mesmas parcelas → resultado original (`Replay`); mesma chave com outras parcelas ou outra cobrança → `idempotencia-divergente`
- [ ] T064 [P] [US5] Criar `it/AprovacaoCobrancaTests.cs`: cenários 7 a 9 da US5 e quickstart §3, passos 6 a 8, pela API, com a bandeira de teste (aprovação em 2x no cartão da destinatária; limite insuficiente → `422` e cobrança pendente; cartão pendente de registro e cartão vencido com relógio ajustável → `422`; repetição com a mesma chave → mesma resposta sem nova compra; outras parcelas → `409`; lojista notificado com `PagamentoCobrancaAprovado`); sem token e com token inválido → `401`; token de PJ (sem a permissão `PagarCobrancaCartao`) → `403`; erros no formato `ProblemDetails`; duas aprovações simultâneas da mesma cobrança → uma compra só (acrescentar em `it/ConcorrenciaPagamentoTests.cs`)

### Aprovação: implementação

- [ ] T065 [US5] Acrescentar em `mcac/MotivoRecusa.cs` "`SemCartao = 8`" e "`CartaoVencido = 9`" e em `mcac/ErrosCartoes.cs` `SemCartao` (`sem-cartao-credito`, "Você não tem cartão de crédito.") e `CartaoVencido` (`cartao-vencido`, "O seu cartão está vencido."), ambos `TipoErro.RegraDeNegocio`, com títulos e o mapeamento em `De(motivo)` (T062 verde)
- [ ] T066 [US5] Acrescentar em `mcac/IPagamentosCartoes.cs` o `PedidoAutorizacaoTitular`, `ObterAprovadoDoTitularPorChaveAsync` e `AutorizarComCartaoDoTitularAsync` (contracts/contratos-publicos.md) e implementar em `mca/Application/Cartoes/PagamentosCartoes.cs`, extraindo de `AutorizarAsync` um caminho interno único que recebe número e validade já conferidos (T061 verde)
- [ ] T067 [US5] Extrair de `mco/Application/Cobrancas/PagarCobranca.cs` o trecho comum (bloqueio da cobrança, nova checagem de idempotência, status, lojista, recusa, `PagamentoCobranca.Executar`, gravação e duplicidade) para `mco/Application/Cobrancas/ExecucaoPagamentoCobranca.cs`, sem mudar o comportamento (`ut/Application/Cobrancas/PagarCobrancaTests.cs` e `it/PagamentoCobrancaTests.cs` verdes)
- [ ] T068 [US5] Criar `mco/Application/Cobrancas/AprovarCobranca.cs` sobre o trecho do T067, usando `AutorizarComCartaoDoTitularAsync` e `ObterAprovadoDoTitularPorChaveAsync`, e exigindo que o usuário seja o destinatário; acrescentar a tag `origem` (`link` ou `aprovacao`) em `bank.cobrancas.autorizacoes` (Cartões, `mca/Application/Observabilidade/MetricasCartoes.cs`), com teste em `ut/Application/Cartoes/PagamentosCartoesTests.cs` (T063 verde)
- [ ] T069 [US5] Acrescentar em `mco/Endpoints/CobrancasEndpoints.cs` a rota `POST /api/cobrancas/{cobrancaId}/aprovar` (`RequireAuthorization(politicasPagador)`, as mesmas políticas de `/pagar`: usuário autenticado e permissão `PagarCobrancaCartao`; `.ComChaveIdempotencia(...)`, corpo opcional `{ "parcelas" }`, resposta `PagamentoResposta`, `ProducesProblem` de 400, 401, 403, 404, 409, 422 e 503) e os títulos novos em `mco/Endpoints/ProblemasCobrancas.cs` (T064 verde)
- [ ] T070 [US5] Atualizar `it/Contratos/openapi-cobrancas.main.json` com a rota nova, só com acréscimos; rodar a suíte; commitar ("feat(cartoes,cobrancas): aprovação da cobrança direcionada com o cartão da PF (spec 028)")

**Checkpoint**: os cinco gatilhos funcionando; a cobrança direcionada é aprovada pela própria PF.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [ ] T071 Criar `mno/Infrastructure/Retencao/LimpezaNotificacoesHospedada.cs` (no molde de `LimpezaSessoesHospedado`): a cada `IntervaloLimpeza`, apaga em lotes de 1.000 as notificações com `criado_em < agora − RetencaoDias` até não sobrar nenhuma, por LINQ (`Where(n => n.CriadoEm < corte).OrderBy(n => n.Id).Take(1000).ExecuteDeleteAsync()`), sem SQL em string no C#, com a métrica `removidas`; registrar no `AddModuloNotificacoesWorker`; testes em `it/LimpezaNotificacoesTests.cs` (91 dias removida, 89 dias mantida, lote maior que 1.000, duas instâncias ao mesmo tempo sem erro) (FR-022, R11)
- [ ] T072 [P] Acrescentar em `it/DadosSensiveisTelemetriaTests.cs` e `it/DadosSensiveisMensageriaTests.cs` os fluxos novos: nenhum log, métrica, span ou payload de evento com documento, número de cartão, nome em tag ou texto da notificação
- [ ] T073 [P] Conferir `arq/` (camadas, fronteiras: Notificações só com contratos de Identidade, Transferências, Cobranças e Cartões; Cartões sem conhecer Cobranças nem Notificações; ids tipados), com a lista de exceções vazia
- [ ] T074 [P] Criar ou acrescentar o teste de resiliência (SC-005) em `it/NovaTentativaEDlqTests.cs`: com os consumidores de Notificações parados, transferência, emissão e aprovação de cobrança respondem normalmente; ao voltar, cada notificação aparece uma vez
- [ ] T075 [P] Acrescentar em `specs/023-modulo-notificacoes/` (nota no `plan.md` ou no contrato do módulo) que o módulo passou a ter rotas e a notificação ao cliente na spec 028, e expor no `docker-compose.yml`, no padrão de `Cartoes__JurosAtrasoMensalPercentual` e `Sessao__*`, `Notificacoes__RetencaoDias: ${NOTIFICACOES_RETENCAO_DIAS:-90}` (Worker e API) e `Cartoes__AntecedenciaLembreteDias: ${ANTECEDENCIA_LEMBRETE_DIAS:-3}` (Worker)
- [ ] T076 Executar o roteiro do [quickstart.md](quickstart.md) (§2 a §6) com `docker compose up -d --build` e registrar o resultado, incluindo o tempo entre a operação e a notificação visível (SC-003, até 1 minuto)
- [ ] T077 Rodar `dotnet test --solution src/backend/Bank.slnx` e `dotnet ef migrations has-pending-model-changes` em Notificações, Cobranças e Cartões; tudo verde
- [ ] T078 Abrir o PR para `main` com `--assignee @me` e `Closes #71` na descrição; ao finalizar, marcar `[x]` na issue #71 os itens executados e comentar na #70 que a cobrança direcionada (emissão, acesso e aprovação) já existe, ficando para ela a lista de recebidas, a recusa e a expiração

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Fase 1)**: sem dependência.
- **Foundational (Fase 2)**: depende da Fase 1 e **bloqueia todas as histórias**.
- **US1 (Fase 3)**: depende da Fase 2.
- **US2 (Fase 4)** e **US3 (Fase 5)**: dependem da Fase 2; podem andar em paralelo com a US1, mas o
  teste ponta a ponta (T022, T027) usa a rota da US1.
- **US4 (Fase 6)**: depende da Fase 2. Os blocos de Cartões (T030–T038) e de Notificações (T039–T045)
  podem andar em paralelo depois do T034 (contratos dos eventos).
- **US5 (Fase 7)**: depende da Fase 2 e da US3 (a aprovação notifica o lojista pelo T028). Dentro dela,
  a emissão (T047–T060) vem antes da aprovação (T061–T070).
- **Polish (Fase 8)**: depois de todas as histórias.

### Within Each User Story

- Testes escritos e falhando antes da implementação.
- Domain → Application → Infrastructure → Endpoints.
- Commit verde no fim de cada bloco marcado com "commitar".

### Parallel Opportunities

- Fase 2: T003 e T004.
- US1: T012–T014.
- US2 e US3: T021–T022 e T026–T027, entre si.
- US4: T030–T033 e T039–T042.
- US5: T047–T052 e T061–T064.
- Polish: T072–T075.

## Parallel Example: User Story 4 (testes)

```text
Task: "T030 ContratoEventosTests FaturaLiberadaV1 e LembreteVencimentoGeradoV1"
Task: "T031 FaturaTests MarcarLembreteVencimento"
Task: "T032 ProcessarCartoesDoDiaTests liberação e lembrete"
Task: "T039 LeitorFaturaLiberadaTests e LeitorLembreteVencimentoTests"
Task: "T040 NotificarFaturaTests"
```

## Parallel Example: User Story 5 (testes da emissão)

```text
Task: "T047 CobrancaTests destinatário e PodeSerVistaPor"
Task: "T048 CobrancasTests validação e acesso"
Task: "T049 ContratoEventosTests CobrancaEmitidaV1"
Task: "T050 PossuiCartaoAtivoAsync"
Task: "T051 it/CobrancasTests.cs direcionada"
```

## Implementation Strategy

### MVP First

1. Fases 1 e 2 (modelo e migration de Notificações).
2. Fase 3 (US1): caixa de notificações pela API.
3. Fase 4 (US2): transferência recebida.
4. **Parar e validar**: quickstart §2. Pode virar um PR próprio (plan.md, "Riscos").

### Incremental Delivery

1. Fundação → US1 + US2 (MVP).
2. US3 (pagamento ao lojista).
3. US4 (faturas, com os eventos novos de Cartões).
4. US5 (cobrança direcionada: emissão e notificação; depois a aprovação).
5. Retenção, polimento e o PR.
