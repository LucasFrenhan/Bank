---

description: "Lista de tarefas da feature 022-modulo-cobrancas"
---

# Tasks: Módulo Cobranças

**Input**: Design documents from `specs/022-modulo-cobrancas/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII).

- Comportamento novo ou rede de segurança (unidade do módulo, contrato HTTP, migração de schema): o
  teste é escrito antes e falha primeiro.
- Código movido: a prova é a suíte existente, com as mudanças permitidas pelo FR-027 (só referências:
  namespaces, projetos, acesso interno para testes e o schema `cobrancas` no SQL de preparação).

**Organization**: as fases seguem a **ordem de execução do plano** (research R1), não a prioridade.

- **A fundação** cria os projetos, o `ModuloCobrancas` vazio e o `CobrancaId` no contrato.
- **US3** leva `CobrancaPagaV1` ao contrato e passa o evento pela `ISaidaDeEventos`, ainda com o código
  de Cobranças no núcleo antigo.
- **US1, US2 e US4 (parte 1)** movem o código para o módulo (commit intermediário, sem build nos hosts e
  testes).
- **US1 e US5 (parte 2)** religam hosts e testes e fecham a verificação de fronteira. A T040 é o
  primeiro ponto verde desde a T014.
- **US6** leva os dados para o schema `cobrancas`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `sk/` | `back/src/SharedKernel/Bank.SharedKernel/` |
| `mco/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas/` |
| `mcc/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas.Contratos/` |
| `mca/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes/` |
| `mtr/` | `back/src/Modulos/Transferencias/` |
| `dom/` | `back/src/Bank.Domain/` |
| `app/` | `back/src/Bank.Application/` |
| `infra/` | `back/src/Bank.Infrastructure/` |
| `mig/` | `infra/Persistencia/Migrations/` |
| `api/` | `back/src/Bank.Api/` |
| `wrk/` | `back/src/Bank.Worker/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `fe/` | `src/frontend/` |

**Convenção para mover código**:

- usar `git mv`;
- trocar o namespace para `Bank.Modulos.Cobrancas.<Camada>.<Pasta>`;
- trocar `public` por `internal` (exceto `ModuloCobrancas` e os tipos do contrato);
- manter nomes de classe, membros, comentários, mensagens de log e `EventId`.

**Convenção para migrations**:

- gerar com `dotnet ef migrations add <Nome> --project <projeto> --startup-project back/src/Bank.Api --context <Contexto>`;
- trocar a classe gerada para `internal` quando for do módulo;
- SQL em arquivo `.sql` embutido, lido pelo leitor de SQL do assembly (constituição, Restrições
  Técnicas).

---

## Phase 1: Setup

**Purpose**: linha de base para provar "sem mudança".

- [X] T001 Registrar a linha de base na `main` (worktree `../bank-main`, quickstart):
  - contagem de testes por projeto com `dotnet test --solution src/backend/Bank.slnx -c Release`;
  - OpenAPI normalizado com `jq -S '.tags |= sort_by(.name)'`, salvo no scratchpad como
    `openapi-main.json`;
  - trecho normalizado das rotas de `/api/v1/cobrancas` (emitir, `minhas`, `codigo/{codigo}`,
    `{cobrancaId}`, `{cobrancaId}/cancelar`, `{cobrancaId}/pagar`) e `/api/v1/recebiveis` (listar,
    `{recebivelId}`, `{recebivelId}/antecipar`), com os schemas referenciados, salvo como
    `it/Contratos/openapi-cobrancas.main.json` (base da T037);
  - um payload de `cobranca.paga` serializado na `main` (o de `ContratoEventosTests` serve) para
    comparar byte a byte na T013;
  - anotar tudo no rascunho do PR (SC-001, SC-002).

---

## Phase 2: Foundational (projetos e contrato) — etapa 1, parte 1

**Purpose**: projetos do módulo, ponto de registro vazio nos hosts e `CobrancaId` no contrato
(research R3, R16).

**⚠️ CRITICAL**: as demais fases dependem desta.

- [X] T002 Criar `mcc/Bank.Modulos.Cobrancas.Contratos.csproj` no padrão de
  `mtr/Bank.Modulos.Transferencias.Contratos` (só `Bank.SharedKernel`, sem pacotes; MOD-04).
- [X] T003 Criar `mco/Bank.Modulos.Cobrancas.csproj` no padrão de `mca/Bank.Modulos.Cartoes.csproj`:
  - referências: contrato de Cobranças, contratos de Identidade, Contas e Cartões, `Bank.SharedKernel`,
    `Bank.SharedKernel.Infrastructure` e `Bank.SharedKernel.Web`; nenhum pacote novo (R16);
  - `InternalsVisibleTo` para `Bank.UnitTests`, `Bank.IntegrationTests` e `Bank.ArchitectureTests`;
  - `EmbeddedResource` para `Infrastructure/Persistencia/Sql/**/*.sql`.
- [X] T004 Incluir os dois projetos em `back/Bank.slnx` e os `COPY` dos `.csproj` em `back/Dockerfile`;
  referenciar o módulo em `api/Bank.Api.csproj`, `wrk/Bank.Worker.csproj` e nos três projetos de teste,
  e o contrato em `dom/Bank.Domain.csproj` (`Cobranca` usa `CobrancaId` até a T015; mesmo padrão dos
  contratos de Identidade, Contas, Transferências e Cartões), `app/Bank.Application.csproj` e
  `infra/Bank.Infrastructure.csproj`.
- [X] T005 Criar `mco/ModuloCobrancas.cs` (única classe pública do módulo), por enquanto com
  `AddModuloCobrancas`, `AddModuloCobrancasApi`, `AddModuloCobrancasWorker` e `MapModuloCobrancas`
  vazios, e as constantes `NomeMedidor = "Bank.Cartoes"`, `NomeMedidorProcessamento =
  "Bank.Processamento"` e `NomeFonteProcessamento = "Bank.Processamento"` (research R10).
- [X] T006 Acrescentar a linha de Cobranças **depois da de Cartões** em `api/Modulos/RegistroModulos.cs`
  (`AddModuloCobrancas().AddModuloCobrancasApi()` e `MapModuloCobrancas()`) e
  `wrk/Modulos/RegistroModulos.cs` (`AddModuloCobrancas().AddModuloCobrancasWorker()`) (research R12).
- [X] T007 `git mv dom/Cobrancas/CobrancaId.cs mcc/CobrancaId.cs`, namespace
  `Bank.Modulos.Cobrancas.Contratos`, continua `public readonly record struct CobrancaId(Guid Valor) :
  IIdentificador<CobrancaId>` com `De` e `Novo` (UUIDv7); trocar os usings no núcleo antigo, nos
  hosts, no módulo Cartões (se citar) e nos testes. Nenhum outro membro.

**Checkpoint**: build verde; os hosts registram o módulo (ainda sem serviços).

---

## Phase 3: User Story 3 - Evento `cobranca.paga` igual, consumido pelo contrato (Priority: P1) — etapa 1, parte 2

**Goal**: o formato V1 vai para o contrato, o pagamento grava o evento pela `ISaidaDeEventos` e o
leitor e o consumidor de notificações usam só o contrato (research R3 a R5).

**Independent Test**: `ContratoEventosTests`, `EventoOutboxTests`, `LeitorCobrancaPagaTests`,
`NotificarCobrancaPagaTests`, `NotificacoesCobrancaTests`, `TopologiaMensageriaTests` e
`DadosSensiveisMensageriaTests` verdes sem mudança de asserção; payload igual ao da T001.

- [X] T008 [US3] `git mv infra/Mensageria/Contratos/CobrancaPagaV1.cs mcc/CobrancaPagaV1.cs`, agora
  `public`, namespace do contrato, conforme [contracts/contrato-publico-cobrancas.md](contracts/contrato-publico-cobrancas.md):
  - constantes `Tipo = "cobranca.paga"`, `VersaoAtual = 1`, `TipoEventoValor = "CobrancaPaga"`;
  - propriedades na ordem `eventoId`, `tipoEvento`, `versao`, `cobrancaId`, `lojistaUsuarioId`,
    `pagadorUsuarioId`, `valor`, `ultimosDigitosCartao` ("exatamente 4 dígitos, validados no
    construtor"), `ocorridoEm`, `lojistaNome` ("opcional, omitido quando nulo");
  - `Json` com `JsonSerializerDefaults.Web` (mesmos valores de `JsonEventos.Opcoes`) e `Serializar()`;
  - o `De(CobrancaPaga)` sai do contrato (vira o conversor da T009).
- [X] T009 [US3] Criar `infra/Persistencia/EventoIntegracaoCobranca.cs` (interno; vai para o módulo na
  T020): converte `CobrancaPaga` em `CobrancaPagaV1` e em `EventoDeIntegracao(EventoId, Tipo,
  VersaoAtual, payload, OcorridoEm)`, no padrão do conversor de Transferências em `mtr/`.
- [X] T010 [US3] `infra/Persistencia/CobrancaRepositorio.cs`: `Adicionar(ExecucaoPagamento)` deixa de
  adicionar `EventoOutbox` e passa a chamar `ISaidaDeEventos.Adicionar(EventoIntegracaoCobranca.De(...))`
  na mesma unidade de trabalho; remover `EventoOutbox.De(CobrancaPaga)` de `infra/Mensageria/EventoOutbox.cs`.
- [X] T011 [US3] Núcleo antigo pelo contrato (research R4):
  - `infra/Mensageria/LeitorCobrancaPaga.cs`: `CobrancaPagaV1.Tipo`, `.VersaoAtual` e `.Json`;
  - `infra/Mensageria/ConsumidorNotificacoesCobranca.cs`: `CobrancaPagaV1.Tipo`;
  - `app/Abstracoes/INotificadorCobranca.cs` (`NotificacaoCobranca`) e
    `app/Notificacoes/NotificarCobrancaPaga.cs`: `CobrancaId` do contrato;
  - `TopologiaMensageria.Cobrancas`, fila `notificacoes.cobrancas.fila` e publicador sem mudança.
- [X] T012 [P] [US3] Ajustar só as referências de `ut/Infrastructure/ContratoEventosTests.cs`,
  `ut/Infrastructure/EventoOutboxTests.cs` (cobrança pelo conversor `EventoIntegracaoCobranca`),
  `ut/Infrastructure/LeitorCobrancaPagaTests.cs` e `ut/Application/NotificarCobrancaPagaTests.cs`.
- [X] T013 [US3] Verificar:
  - `git grep -n "Bank.Domain.Cobrancas" -- back/src/Bank.Infrastructure/Mensageria back/src/Bank.Application/Notificacoes back/src/Bank.Application/Abstracoes/INotificadorCobranca.cs`
    vazio;
  - payload igual ao da T001;
  - build e suíte verdes, com `NotificacoesCobrancaTests` e `PagamentoCobrancaTests` sem mudança de
    asserção.
- [X] T014 [US3] Commit `refactor(cobrancas): contrato público e evento cobranca.paga pela saída de eventos`.

**Checkpoint**: o núcleo antigo só conhece Cobranças pelo contrato; o evento segue igual.

---

## Phase 4: User Story 1/2/4 (parte 1) - Cobranças como módulo (Priority: P1) — etapa 2

**Goal**: domínio, aplicação, infraestrutura, rotina de liquidação e endpoints no módulo, com
`CobrancasDbContext` ainda em `public` (research R6 a R12). **Commit intermediário**: hosts e testes
ainda não compilam (religados na Phase 5).

- [X] T015 [US1] `git mv` do domínio para `mco/Domain/` com a convenção de mover código:
  `dom/Cobrancas/{Cobranca,CodigoCobranca,DescricaoCobranca,ErrosCobranca,PagamentoCobranca}.cs` e
  `dom/Recebiveis/{Recebivel,RecebivelId,ErrosRecebivel}.cs`. `ErrosCobranca.Titulos` e
  `ErrosRecebivel.Titulos` com os textos de hoje (`cobranca-nao-encontrada`, `cobranca-nao-pendente`,
  `recebivel-nao-encontrado`, `recebivel-nao-antecipavel`) (research R9).
- [X] T016 [US1] `git mv` da aplicação para `mco/Application/`:
  - `app/Cobrancas/{EmitirCobranca,ConsultarCobranca,ConsultarCobrancaPorCodigo,CancelarCobranca,PagarCobranca,DetalheCobranca}.cs`
    → `mco/Application/Cobrancas/` (`ListarMinhasCobrancas` está em `ConsultarCobranca.cs` e vai com ele);
  - `app/Recebiveis/{ConsultarRecebiveis,AnteciparRecebivel}.cs` → `mco/Application/Recebiveis/`;
  - `app/Abstracoes/{ICobrancaRepositorio,ICobrancaConsultas,IRecebivelRepositorio,IRecebivelConsultas}.cs`
    → `mco/Application/Abstracoes/`;
  - `app/Observabilidade/MetricasCobrancas.cs` → `mco/Application/Observabilidade/` (medidor
    `Bank.Cartoes`, `bank.cobrancas.emitidas`, `bank.cobrancas.canceladas`,
    `bank.recebiveis.antecipados`, mesmos nomes, unidades e descrições).
- [X] T017 [US4] Rotina de liquidação (research R11):
  - `git mv app/Processamento/ProcessarDia.cs mco/Application/Processamento/ProcessarRecebiveisDoDia.cs`,
    classe `ProcessarRecebiveisDoDia`, mantendo `ResumoProcessamento`, fonte e span
    (`Bank.Processamento`, `processamento diario`), mensagens de log e uma transação por recebível;
  - `git mv app/Observabilidade/MetricasProcessamento.cs mco/Application/Observabilidade/MetricasProcessamentoRecebiveis.cs`,
    classe `MetricasProcessamentoRecebiveis`, medidor `Bank.Processamento`, etapa `liquidacao`, mesmos
    instrumentos;
  - `git mv infra/Processamento/ProcessamentoDiarioHospedado.cs mco/Infrastructure/Processamento/ProcessamentoRecebiveisHospedado.cs`,
    classe `ProcessamentoRecebiveisHospedado`, herdando `RotinaDiariaHospedada` (seção
    `ProcessamentoDiario`), com a mesma mensagem de falha.
- [X] T018 [US2] Criar `mco/Application/Abstracoes/IUnidadeDeCobrancas.cs` com `ResultadoGravacao`
  interno (`Ok`, `ChaveDuplicada`, `CodigoDeCobrancaDuplicado`) e trocar `IUnidadeDeTrabalhoNucleo`
  por ela em `EmitirCobranca`, `CancelarCobranca`, `PagarCobranca`, `AnteciparRecebivel` e
  `ProcessarRecebiveisDoDia` (research R6). Remover `app/Abstracoes/IUnidadeDeTrabalhoNucleo.cs`.
- [X] T019 [US2] Conferir que `PagarCobranca` e `AnteciparRecebivel` usam de outros módulos só
  `IPagamentosCartoes`, `IConsultasCartoes`, `IConsultasIdentidade`, `IConsultasContas` e
  `IMovimentacaoContas` (R2): `rg -n "Modulos\.(Cartoes|Contas|Identidade)\.(Domain|Application|Infrastructure)" back/src/Modulos/Cobrancas`
  vazio.
- [X] T020 [US1] Infraestrutura no módulo (research R5 a R7):
  - `git mv infra/Persistencia/Configuracoes/{CobrancaConfiguracao,RecebivelConfiguracao}.cs mco/Infrastructure/Persistencia/Configuracoes/`,
    sem mudar nomes de coluna, índice (`ux_cobrancas_codigo`, `ix_cobrancas_lojista`,
    `ux_recebiveis_cobranca_id`, `ix_recebiveis_lojista`, `ix_recebiveis_devidos`, `ux_recebiveis_chave`),
    check nem a FK interna `fk_recebiveis_cobrancas` (Restrict);
  - `git mv infra/Persistencia/{CobrancaRepositorio,CobrancaConsultas,RecebivelRepositorio,RecebivelConsultas,EventoIntegracaoCobranca}.cs mco/Infrastructure/Persistencia/`;
  - `git mv infra/Persistencia/Sql/Consultas/{BloquearCobranca,BloquearRecebivel}.sql mco/Infrastructure/Persistencia/Sql/Consultas/`
    e criar `SqlCobrancas` (leitor do assembly, como `SqlCartoes`);
  - criar `CobrancasDbContext` (`Cobrancas`, `Recebiveis`, conversores de `UsuarioId`, `CarteiraId`,
    `CobrancaId` e `RecebivelId`; sem schema padrão ainda; histórico já configurado como
    `cobrancas.__EFMigrationsHistory`);
  - criar `UnidadeDeCobrancas`: delega a `IUnidadeDeTrabalho`; traduz `CobrancaConfiguracao.IndiceCodigo`
    → `CodigoDeCobrancaDuplicado`, `RecebivelConfiguracao.IndiceChave` e
    `RestricoesCartoes.EhPagamentoDuplicado` → `ChaveDuplicada`; outra restrição relança (500);
  - criar `MigracoesCobrancasNaInicializacao` (lê `Persistencia:AplicarMigracoesNaInicializacao`), no
    padrão de `MigracoesCartoesNaInicializacao`.
- [X] T021 [US1] `git mv api/Endpoints/{CobrancasEndpoints,RecebiveisEndpoints}.cs mco/Endpoints/` com os
  mesmos grupos, tags, nomes de operação, resumos, políticas e DTOs; criar `mco/Endpoints/ProblemasCobrancas.cs`
  combinando `ErrosCobranca.Titulos` e `ErrosRecebivel.Titulos` com `ErrosCartoes.Titulos`,
  `ErrosIdempotencia.Titulos`, `ErrosIdentidade.Titulos` e `ErrosContas.Titulos`, como `ProblemasCartoes`
  (research R9).
- [X] T022 [US1] Preencher `mco/ModuloCobrancas.cs` (research R8, R12):
  - `AddModuloCobrancas`: `CobrancasDbContext` no banco compartilhado, repositórios, consultas,
    `IUnidadeDeCobrancas`;
  - `AddModuloCobrancasApi`: calendário, `MetricasCobrancas`, os 9 casos de uso e
    `MigracoesCobrancasNaInicializacao`;
  - `AddModuloCobrancasWorker`: `MetricasProcessamentoRecebiveis`, `ProcessarRecebiveisDoDia` e
    `AddRotinaDiaria<ProcessamentoRecebiveisHospedado>()`;
  - `MapModuloCobrancas`: `/api/v1/cobrancas` e `/api/v1/recebiveis`.
- [X] T023 [US1] Núcleo antigo sem Cobranças:
  - `infra/Persistencia/BankDbContext.cs`: sem os 2 `DbSet`, configurações e conversores de Cobranças;
  - remover `infra/Persistencia/UnidadeDeTrabalho.cs` e o registro de `IUnidadeDeTrabalhoNucleo`;
  - `app/DependencyInjection.cs` sem `MetricasCobrancas`, os 9 casos de uso, `ProcessarDia` e
    `MetricasProcessamento`; `infra/DependencyInjection.cs` sem os 4 repositórios/consultas e sem a
    rotina `ProcessamentoDiarioHospedado` (o `ConsumidorNotificacoesCobranca` fica);
  - `api/ErrorHandling/ResultadoHttpExtensions.cs`: sem os títulos de cobrança e recebível e sem os de
    cartão e fatura que sobraram da spec 021 (research R9).
- [X] T024 [US1] Migrations:
  - núcleo: `RemoverCobrancasDoNucleo` (`BankDbContext`), **editada** para `Up` e `Down` vazios (sem
    `DropTable`; research R13);
  - módulo: `LinhaDeBase` (`CobrancasDbContext`, em `mco/Infrastructure/Persistencia/Migrations/`) com
    `Up` e `Down` vazios.
- [X] T025 [US1] Commit intermediário `refactor(cobrancas): Cobranças como módulo` (o build dos hosts e
  testes volta na Phase 5; o projeto do módulo compila sozinho:
  `dotnet build back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas -warnaserror`).

---

## Phase 5: User Story 1/5 (parte 2) - Hosts, testes e fronteiras (Priority: P1) — etapa 3

**Goal**: os hosts só registram o módulo, os testes usam as referências novas e a verificação de
fronteira passa com a lista vazia.

**Independent Test**: suíte inteira verde (T040); `FronteirasTests` com `ExcecoesConhecidas` vazia;
`ContratoHttpCobrancasTests` igual à `main`.

### Testes novos (escrever antes)

- [X] T026 [P] [US2] Criar `ut/Infrastructure/Cobrancas/UnidadeDeCobrancasTests.cs` a partir de
  `ut/Infrastructure/UnidadeDeTrabalhoNucleoTests.cs` (`git mv`), com as mesmas asserções: índice de
  código → `CodigoDeCobrancaDuplicado`; índice de chave do recebível e pagamento duplicado de Cartões →
  `ChaveDuplicada`; outra restrição relança.
- [X] T027 [P] [US1] Criar `it/ContratoHttpCobrancasTests.cs` (falha primeiro se algo mudou), no padrão de
  `it/ContratoHttpCartoesTests.cs`, comparando as rotas de `/api/v1/cobrancas` e `/api/v1/recebiveis`
  com `it/Contratos/openapi-cobrancas.main.json` (T001).

### Implementação

- [X] T028 [US1] Hosts:
  - `api/Program.cs`: sem `MapCobrancasEndpoints` e `MapRecebiveisEndpoints`;
  - `api/Observability/TelemetryExtensions.cs`: + `AddMeter(ModuloCobrancas.NomeMedidor)`;
  - `wrk/Observability/TelemetriaWorker.cs`: + `ModuloCobrancas.NomeFonteProcessamento` e
    `ModuloCobrancas.NomeMedidorProcessamento` (mesmos valores; o OpenTelemetry ignora repetidos;
    research R10).
- [X] T029 [P] [US1] Testes de domínio para `ut/Domain/Cobrancas/` com `git mv`: `CobrancaTests`,
  `CodigoCobrancaTests`, `RecebivelTests`; namespace `Bank.UnitTests.Domain.Cobrancas`; só usings.
- [X] T030 [P] [US1] Testes de aplicação para `ut/Application/Cobrancas/` com `git mv`: `CobrancasTests`,
  `PagarCobrancaTests`, `RecebiveisTests` e `ProcessarDiaTests` (renomeado para
  `ProcessarRecebiveisDoDiaTests`, chamando a classe nova); dublês de unidade passam a implementar
  `IUnidadeDeCobrancas`. Só referências.
- [X] T031 [P] [US1] Testes de integração: `CartoesApiFactory` (`ProcessarDiaAsync` chama
  `ProcessarRecebiveisDoDia`), `CobrancasTests`, `PagamentoCobrancaTests`, `ConcorrenciaPagamentoTests`,
  `RecebiveisTests`, `ProcessamentoDiarioTests`, `NotificacoesCobrancaTests`, `AtomicidadeMovimentacaoTests`,
  `DadosSensiveisCartaoTests`, `OrigemLancamentoGravacaoTests`, `RestricoesCartoesTests`, `ApiCartoes` e
  os demais que resolvem tipos de Cobranças passam a usar `CobrancasDbContext` e os tipos internos via
  `InternalsVisibleTo`. Só referências. Não mexer em `CodigoCobrancaMigracaoTests`,
  `MigracaoOrigemLancamentoTests` e `MigracaoCartoesTests` além de usings.
- [X] T032 [P] [US1] `ut/ErrorHandling/ResultadoHttpExtensionsTests.cs`: casos de cobrança, recebível,
  cartão e fatura passam a exercitar `ProblemasCobrancas`/`ProblemasCartoes`, com os mesmos `type`,
  status e título esperados.
- [X] T033 [US5] Arquitetura:
  - `arq/IdentificadoresTipadosTests.cs`: `"Cobrancas"` em `Contextos()` com o `CobrancasDbContext` e
    `CobrancaId` do contrato;
  - `arq/SqlEmbutidoTests.cs`: `ModuloCobrancas_ArquivosSqlEstaoEmbutidosEPodemSerLidos` com
    `Consultas/BloquearCobranca.sql` e `Consultas/BloquearRecebivel.sql`; tirar os dois do teste do
    núcleo antigo;
  - `arq/Modulos/PontoDeRegistroTests.cs` (e demais testes de módulo) com Cobranças;
  - `arq/Modulos/ExcecoesConhecidas.cs` continua vazia.
- [X] T034 [US5] Teste de fronteira negativo (US5, Independent Test), no padrão do exemplo de Cartões
  (spec 021):
  - em `back/tests/Bank.ArchitectureTests.Exemplos/Violacoes/Iscas.cs`, uma isca
    `namespace Bank.Modulos.Cobrancas.Domain` com uma classe `Cobranca`;
  - em `back/tests/Bank.ArchitectureTests.Exemplos/Violacoes/ForaDosModulos.cs`, um tipo fora dos
    módulos que referencia `Modulos.Cobrancas.Domain.Cobranca`;
  - conferir que a regra de `FronteirasTests` o acusa.
- [X] T035 [US5] Fronteira por busca (quickstart, passo 2):
  `git grep -n "Bank.Domain.Cobrancas\|Bank.Domain.Recebiveis\|Bank.Application.Cobrancas\|Bank.Application.Recebiveis" -- back/src`
  vazio; `git grep -n "Bank\.\(Domain\|Application\|Infrastructure\|Api\|Worker\)" -- back/src/Modulos/Cobrancas`
  vazio (FR-020); `git diff main -- back/src/Modulos/Cartoes/Bank.Modulos.Cartoes.Contratos` vazio
  (FR-021).
- [X] T036 [US2] Só verificação, sem mudança de asserção: `PagamentoCobrancaTests`,
  `ConcorrenciaPagamentoTests`, `AtomicidadeMovimentacaoTests` (casos de cobrança e antecipação),
  `RecebiveisTests` e `DadosSensiveisCartaoTests` (SC-004, SC-006).
- [X] T037 [US1] Rodar `ContratoHttpCobrancasTests` (T027) e conferir diferença zero.
- [X] T038 [US4] Só verificação: `ProcessamentoDiarioTests`, `VolumeProcessamentoTests` e
  `ProcessarRecebiveisDoDiaTests` verdes sem mudança de asserção. Nomes de métricas (FR-005, FR-017,
  SC-002): acrescentar `it/MetricasCobrancasTests.cs` com um `MeterListener` que, depois de emitir,
  cancelar e pagar uma cobrança, antecipar um recebível e rodar `ProcessarDiaAsync`, confere:
  - medidor `Bank.Cartoes` com `bank.cobrancas.emitidas`, `bank.cobrancas.canceladas` e
    `bank.recebiveis.antecipados`;
  - medidor `Bank.Processamento` com os instrumentos `bank.processamento.*` e a tag de etapa
    `liquidacao`;
  - nomes, unidades e tags iguais aos de `MetricasCobrancas` e `MetricasProcessamento` na `main` (T001).
- [X] T039 [US3] Só verificação: `NotificacoesCobrancaTests`, `RastreamentoMensageriaTests` e
  `DadosSensiveisMensageriaTests` verdes.
- [X] T040 [US1] Verificar: `dotnet build back/Bank.slnx -warnaserror` e suíte inteira verde (**primeiro
  ponto verde desde a T014**). Commit `refactor(cobrancas): hosts e testes pelo módulo Cobranças`.

**Checkpoint**: Cobranças extraído; contrato HTTP idêntico; fronteira com zero exceções.

---

## Phase 6: User Story 6 - Dados no schema `cobrancas` (Priority: P2) — etapa 4

**Goal**: as duas tabelas no schema `cobrancas`, com histórico próprio e nenhuma FK entre schemas
(research R13, R14).

**Independent Test**: `MigracaoCobrancasTests` verde em banco vazio e populado; os seis
`has-pending-model-changes` sem mudança.

### Testes da US6 (escrever antes)

- [X] T041 [US6] Criar `it/MigracaoCobrancasTests.cs` (falha primeiro), no padrão de
  `it/MigracaoCartoesTests.cs`:
  - os migradores são aplicados na ordem do research R12, primeiro o `BankDbContext` (até
    `RemoverCobrancasDoNucleo`) e depois o `CobrancasDbContext` (`LinhaDeBase`, `MoverParaSchemaCobrancas`),
    como fazem os serviços hospedados;
  - banco vazio: `cobrancas.cobrancas` e `cobrancas.recebiveis` existem; nada delas em `public`;
  - banco populado na versão da `main` (anterior a `RemoverCobrancasDoNucleo`; cobrança pendente,
    paga com recebível pendente, cancelada, recebível antecipado com chave): linhas preservadas;
    índices e checks presentes (`ux_cobrancas_codigo`, `ck_cobrancas_codigo`,
    `ck_cobrancas_valor_positivo`, `ck_cobrancas_status`, `ck_cobrancas_paga_coerente`,
    `ck_cobrancas_cancelada_coerente`, `ck_cobrancas_recusa_coerente`, `ck_cobrancas_recusa_motivo`,
    `ux_recebiveis_cobranca_id`, `ux_recebiveis_chave`, `ck_recebiveis_valores`,
    `ck_recebiveis_situacao_coerente`);
  - a única FK que toca `cobrancas.*` é `fk_recebiveis_cobrancas`, de `cobrancas.recebiveis` para
    `cobrancas.cobrancas` (FR-024);
  - as colunas de lojista, pagador, carteira de destino e bandeira continuam com índice;
  - reenvio do pagamento e da antecipação com as chaves de antes devolve o resultado original (SC-007);
  - `cobrancas."__EFMigrationsHistory"` com `LinhaDeBase` e `MoverParaSchemaCobrancas`.

### Implementação da US6

- [X] T042 [US6] `HasDefaultSchema("cobrancas")` e `Schema = "cobrancas"` no `CobrancasDbContext`.
- [X] T043 [US6] Gerar `MoverParaSchemaCobrancas` (`CobrancasDbContext`) e editar: `EnsureSchema("cobrancas")`
  e `RenameTable` de `cobrancas` e `recebiveis` com `newSchema: "cobrancas"` (sem trigger); `Down` com
  `RenameTable` de volta (`newSchema: "public"`) e `DropSchema` só se vazio.
- [X] T044 [US6] `mco/Infrastructure/Persistencia/Sql/Consultas/BloquearCobranca.sql` com
  `cobrancas.cobrancas` e `BloquearRecebivel.sql` com `cobrancas.recebiveis`.
- [X] T045 [P] [US6] SQL de preparação dos testes de integração com `cobrancas.<tabela>` (research R14):
  `RestricoesCartoesTests`, `RecebiveisTests` (`UPDATE recebiveis`), `ProcessamentoDiarioTests`
  (`'recebiveis'::regclass` → `'cobrancas.recebiveis'::regclass`), `VolumeProcessamentoTests`. Não
  mexer em `CodigoCobrancaMigracaoTests`, `MigracaoOrigemLancamentoTests` e no trecho de
  `MigracaoCartoesTests` que roda antes da migração (conferir se algum trecho dele roda depois).
- [X] T046 [US6] Verificar:
  - os seis `has-pending-model-changes` (quickstart, passo 3), build e suíte verdes;
  - nenhum SQL fora do módulo toca tabelas de Cobranças (FR-025): os dois comandos abaixo devolvem
    zero linhas:
    - `rg -n "\b(cobrancas|recebiveis)\b" back/src scripts -g '*.sql' | rg -v "Modulos/Cobrancas/|Sql/Migracoes/"`;
    - `rg -n -i "(from|join|update|into|table)\s+(public\.)?(cobrancas|recebiveis)\b" back/src -g '*.cs' | rg -v "Modulos/Cobrancas/|/Migrations/"`;
  - `fe/e2e` sem SQL sobre `cobrancas` ou `recebiveis`.

  Commit `feat(cobrancas): dados no schema cobrancas`.

**Checkpoint**: nenhuma FK, join ou SQL de produção atravessa `cobrancas`.

---

## Phase 7: Polish & Cross-Cutting Concerns — etapa 5

- [X] T047 [P] `docs/desenvolvimento.md`, seção de módulos: Cobranças e o contrato público
  (`CobrancaId`, `CobrancaPagaV1`), o evento pela `ISaidaDeEventos`, a rotina de liquidação no
  módulo, o medidor `Bank.Cartoes` herdado (research R10), a avaliação da RN-03 (FR-011) e o schema
  `cobrancas`; o núcleo antigo restante (só Notificações, #61).
- [X] T048 Seguir o [quickstart.md](quickstart.md), passos 5 e 6:
  - OpenAPI normalizado igual ao `openapi-main.json`;
  - `npm --prefix src/frontend run api:tipos` sem mudança em `fe/src/api/schema.d.ts` (ou só na posição
    dos blocos de `/api/v1/cobrancas` e `/api/v1/recebiveis`; commit `chore(frontend): …` se mudar);
  - Worker com a rodada de recebíveis (`Processamento de {Dia}: ...`) e as métricas
    `bank.processamento.*` com a etapa `liquidacao`;
  - API exportando `bank.cobrancas.emitidas`, `bank.cobrancas.canceladas` e
    `bank.recebiveis.antecipados` no medidor `Bank.Cartoes` (complementa a T038);
  - pagar uma cobrança no Compose e conferir na fila `notificacoes.cobrancas.fila` o mesmo corpo e
    cabeçalhos e as duas notificações gravadas.
- [X] T049 Banco populado (quickstart, passo 4): Compose da `main` com cobranças emitida, paga, cancelada
  e recebível antecipado; subir a branch sobre o mesmo volume e conferir schema, FKs, histórico e o
  reenvio do pagamento e da antecipação com as chaves guardadas.
- [X] T050 Testes e2e (quickstart, passo 7): `recebiveis.spec.ts` e `telasCartao.spec.ts` verdes sem
  mudança.
- [X] T051 Fechamento:
  - comentar na #67 o que foi migrado (schema, tabelas movidas, `LinhaDeBase`, histórico próprio, FK
    interna mantida, o que sobrou no `BankDbContext`: outbox, eventos processados, notificações);
  - marcar na #65 os checkboxes efetivamente concluídos;
  - pôr `**Status**: Implemented` em `spec.md`;
  - commit `docs(cobrancas): guia de desenvolvimento e fechamento da spec 022`.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependências.
- **Foundational (Phase 2)**: depende da T001.
- **US3 (Phase 3)**: depende da Phase 2 (`CobrancaId` no contrato).
- **US1/US2/US4 (Phase 4) → US1/US5 (Phase 5)**: um único bloco de compilação, em sequência. A T040 é o
  primeiro ponto verde desde a T014.
- **US6 (Phase 6)**: depende da T040.
- **Polish (Phase 7)**: depende de todas.

### User Story Dependencies

- **US3** é a primeira: tira a dependência do núcleo antigo sobre o domínio de Cobranças.
- **US1, US2 e US4** andam juntas na extração (mesmos commits).
- **US5** fecha a verificação depois que o código está no módulo.
- **US6** só depois da extração (o `BankDbContext` já não pode mapear as tabelas).

### Within Each User Story

- Testes novos antes da implementação: T026 e T027 antes da T028; T041 antes das T042 a T044.
- Domínio → aplicação → infraestrutura → endpoints → registro.
- Migrations geradas só depois da mudança de modelo correspondente (T024 depois das T020 e T023; T043
  depois da T042).

### Parallel Opportunities

- T012 com T011, depois da T008.
- T026 e T027.
- T029, T030, T031 e T032.
- T045 com T044.
- T047 com T048.

## Parallel Example: User Story 1 (testes)

```text
T029 Testes de domínio em ut/Domain/Cobrancas/
T030 Testes de aplicação em ut/Application/Cobrancas/
T031 Testes de integração
T032 ResultadoHttpExtensionsTests
```

## Implementation Strategy

### MVP First

O menor incremento que cumpre o objetivo da issue é **Phases 1 a 5** (até a T040): Cobranças
extraído, evento pelo contrato, liquidação no módulo, contrato HTTP idêntico e fronteira com zero
exceções. A Phase 3 já é entregável sozinha (verde e sem mudança de fronteira).

### Incremental Delivery

1. Setup, fundação e US3: commit verde (contrato e evento).
2. US1/US2/US4: commit intermediário; Phase 5: commit verde, com o contrato HTTP na T037.
3. US6: schema `cobrancas`, verde.
4. Polish: OpenAPI, Worker, banco populado, e2e, #67 e #65.

## Notes

- Commits em Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- O PR só é aberto quando pedido, com `--assignee @me`.
- Os checkboxes da #65 só são marcados quando o item está efetivamente feito.
- Nenhuma asserção de comportamento muda (FR-027). A T032 só troca a origem dos títulos, com os mesmos
  valores esperados.
