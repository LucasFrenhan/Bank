---

description: "Lista de tarefas da feature 023-modulo-notificacoes"
---

# Tasks: Módulo Notificações

**Input**: Design documents from `specs/023-modulo-notificacoes/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII).

- Comportamento novo ou rede de segurança (adaptador da entrega, manipuladores, partida sem
  manipulador, migração de schema): o teste é escrito antes e falha primeiro.
- Código movido: a prova é a suíte existente, com as mudanças permitidas pelo FR-019 (só referências:
  namespaces, projetos, acesso interno para testes e o schema `notificacoes` no SQL de preparação).

**Organization**: as fases seguem a **ordem de execução do plano** (research R1), não a prioridade.

- **A fundação** cria a entrada de eventos no Shared Kernel (R3).
- **US2** troca o mecanismo de consumo: a base de consumo entrega ao manipulador keyed e usa a
  `IUnidadeDeTrabalho`, ainda com o código de Notificações no núcleo antigo (R4 a R6).
- **US1 e US3 (parte 1)** movem o código para o módulo (commit intermediário, sem build nos hosts e
  testes).
- **US1 e US3 (parte 2)** religam hosts e testes e fecham a verificação de fronteira. A T036 é o
  primeiro ponto verde desde a T014.
- **US4** leva a tabela para o schema `notificacoes`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `sk/` | `back/src/SharedKernel/Bank.SharedKernel/` |
| `mno/` | `back/src/Modulos/Notificacoes/Bank.Modulos.Notificacoes/` |
| `mnc/` | `back/src/Modulos/Notificacoes/Bank.Modulos.Notificacoes.Contratos/` |
| `mco/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas/` |
| `dom/` | `back/src/Bank.Domain/` |
| `app/` | `back/src/Bank.Application/` |
| `infra/` | `back/src/Bank.Infrastructure/` |
| `msg/` | `infra/Mensageria/` |
| `mig/` | `infra/Persistencia/Migrations/` |
| `api/` | `back/src/Bank.Api/` |
| `wrk/` | `back/src/Bank.Worker/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `exe/` | `back/tests/Bank.ArchitectureTests.Exemplos/` |
| `fe/` | `src/frontend/` |

**Convenção para mover código**:

- usar `git mv`;
- trocar o namespace para `Bank.Modulos.Notificacoes.<Camada>.<Pasta>`;
- trocar `public` por `internal` (exceto `ModuloNotificacoes` e o marcador do contrato);
- manter nomes de classe, membros, comentários, mensagens de log e `EventId` (5100, 5101, 5110, 5111).

**Convenção para migrations**:

- gerar com `dotnet ef migrations add <Nome> --project <projeto> --startup-project back/src/Bank.Api --context <Contexto>`;
- trocar a classe gerada para `internal` quando for do módulo.

---

## Phase 1: Setup

**Purpose**: linha de base para provar "sem mudança" (SC-001, SC-002).

- [X] T001 Registrar a linha de base na `main` (worktree `../bank-main`):
  - contagem de testes por projeto com `dotnet test --solution src/backend/Bank.slnx -c Release`;
  - topologia declarada (exchanges, filas, filas de espera, DLQs, bindings, nomes de consumidores)
    conforme `TopologiaMensageria`, e os motivos de invalidade de `LeitorTransferenciaConcluida` e
    `LeitorCobrancaPaga`;
  - medidor `Bank.Notificacoes`, instrumento `bank.notificacoes.enviadas` (unidade e descrição
    "Notificações de transferência enviadas, por papel do destinatário."), dimensão `papel`, e os
    `EventId` 5003 a 5007 (consumo) e 5100, 5101, 5110, 5111 (notificações) com mensagens e campos;
  - anotar tudo no rascunho do PR.

---

## Phase 2: Foundational (entrada de eventos no Shared Kernel) — etapa 1, parte 1

**Purpose**: a abstração técnica que a base de consumo e o módulo vão compartilhar (research R3,
[contracts/entrada-de-eventos.md](contracts/entrada-de-eventos.md)).

**⚠️ CRITICAL**: as demais fases dependem desta.

- [X] T002 (depois da T003) Criar `sk/Aplicacao/EntradaDeEventos.cs` (par de `sk/Aplicacao/SaidaDeEventos.cs`), só BCL,
  namespace `Bank.SharedKernel.Aplicacao`:
  - `public sealed record MensagemDeEvento(string? Tipo, string? IdDaMensagem, int? VersaoNoCabecalho, ReadOnlyMemory<byte> Corpo)`;
  - `public sealed record LeituraDeEvento` com `Guid? EventoId`, `object? Conteudo`, `string? Erro`,
    `bool Valida` (`Conteudo` não nulo), construtor privado e fábricas `Ok(Guid eventoId, object conteudo)`
    e `Invalida(string erro, Guid? eventoId = null)`;
  - `public interface IManipuladorDeEventos` com `string TipoEvento { get; }`,
    `LeituraDeEvento Ler(MensagemDeEvento mensagem)` e
    `Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken)`;
  - comentários XML com as garantias do contrato (sem fila, broker, tipo de evento nem regra de contexto).
- [X] T003 Criar `ut/SharedKernel/LeituraDeEventoTests.cs` antes da T002 (falha primeiro):
  `Ok` é válida com `EventoId` e conteúdo; `Invalida` não é válida, guarda o motivo e o `EventoId`
  opcional; `Ok` com conteúdo nulo lança `ArgumentNullException`.

**Checkpoint**: build verde; nada usa a abstração ainda.

---

## Phase 3: User Story 2 - Mesmas filas, mesma idempotência, mesmo retry e DLQ (Priority: P1) — etapa 1, parte 2

**Goal**: a base de consumo do núcleo antigo monta a `MensagemDeEvento`, resolve o manipulador keyed
pelo nome do consumidor e grava evento processado + efeito pela `IUnidadeDeTrabalho`, ainda com os
notificadores no núcleo antigo (research R4 a R6).

**Independent Test**: `ConsumoIdempotenteTests`, `NovaTentativaEDlqTests`, `NotificacoesAuditoriaTests`,
`NotificacoesCobrancaTests`, `TopologiaTests`, `BrokerIndisponivelTests`, `RastreamentoMensageriaTests`,
`DadosSensiveisMensageriaTests`, `EventoPendenteOutboxTests` e os testes dos leitores verdes sem
mudança de asserção.

### Testes novos (escrever antes)

- [X] T004 [P] [US2] Criar `ut/Infrastructure/MensagemRabbitMqTests.cs` (falha primeiro): o adaptador
  `MensagemRabbitMq.De(ReadOnlyMemory<byte> corpo, IReadOnlyBasicProperties propriedades)` lê `Type`,
  `MessageId` e o cabeçalho `versao` por `CabecalhosMensagem.LerInteiro`, como o leitor lia antes:
  cabeçalho ausente → `VersaoNoCabecalho` nulo; cabeçalho em outro tipo numérico (`long`, `byte[]`
  com texto, se o leitor aceitava) → mesmo valor de hoje; corpo repassado sem cópia de conteúdo.
- [X] T005 [P] [US2] Criar `ut/Infrastructure/ConsumidorSemManipuladorTests.cs` (falha primeiro; teste
  de unidade, porque a checagem acontece antes de qualquer acesso ao broker): um consumidor cuja chave
  não tem `IManipuladorDeEventos` keyed registrado falha no `StartAsync` com
  `InvalidOperationException` citando o nome do consumidor, sem abrir conexão nem declarar consumo no
  broker (research R4).

### Implementação

- [X] T006 [US2] Criar `msg/MensagemRabbitMq.cs` (interno): `static MensagemDeEvento De(ReadOnlyMemory<byte> corpo, IReadOnlyBasicProperties propriedades)`,
  extraindo a leitura de `Type`, `MessageId` e do cabeçalho `versao` que hoje está nos leitores.
- [X] T007 [US2] Leitores recebem `MensagemDeEvento` (research R6), sem mudar regras nem mensagens de
  invalidade:
  - `msg/LeitorTransferenciaConcluida.cs` e `msg/LeitorCobrancaPaga.cs`: `Ler(MensagemDeEvento)` no
    lugar de `(ReadOnlyMemory<byte>, IReadOnlyBasicProperties)`; versão = `VersaoNoCabecalho ?? corpo.versao`;
  - `LeituraMensagem<T>` sem mudança de forma.
- [X] T008 [US2] Criar os manipuladores, por enquanto no núcleo antigo (`msg/`, internos; vão para o
  módulo na T022):
  - `msg/ManipuladorDeEvento.cs`: base abstrata `ManipuladorDeEvento<T> : IManipuladorDeEventos` que
    converte `LeituraMensagem<T>` em `LeituraDeEvento` (`Ok`/`Invalida`, mesmo motivo e `EventoId`) e
    faz o cast do `Conteudo` para `T` num só lugar antes de chamar `ProcessarAsync(T, CancellationToken)`;
  - `msg/ManipuladorTransferenciaConcluida.cs`: `TipoEvento = TransferenciaConcluidaV1.Tipo`, lê com
    `LeitorTransferenciaConcluida`, processa com `INotificadorTransferencia` resolvido do escopo;
  - `msg/ManipuladorCobrancaPaga.cs`: `TipoEvento = CobrancaPagaV1.Tipo`, lê com `LeitorCobrancaPaga`,
    processa com `INotificadorCobranca`;
  - `msg/NomesConsumidores.cs` com as constantes `notificacoes-transferencias` e
    `notificacoes-cobrancas`, usadas só pelos manipuladores e pelo registro keyed. A
    `TopologiaMensageria` **mantém os próprios literais** e não referencia `NomesConsumidores`, porque
    a classe vai para o módulo como `internal` na T022 (research R6). As duas listas são comparadas
    pela T028.
- [X] T009 [US2] `msg/ConsumidorEventos.cs` deixa de ser genérico em `TMensagem` (research R4, R5):
  - remove o `Ler` abstrato; monta a mensagem com `MensagemRabbitMq.De`;
  - abre um escopo por entrega e resolve `GetRequiredKeyedService<IManipuladorDeEventos>(Fila.NomeConsumidor)`;
    a `IUnidadeDeTrabalho`, o `BankDbContext` e o manipulador (com o repositório e o contexto de dados
    que ele usar) são **todos resolvidos desse mesmo escopo**, o que garante o commit único (FR-006);
  - leitura inválida → mesmo caminho de hoje (DLQ sem nova tentativa, mesmo motivo e log);
  - leitura válida → `IUnidadeDeTrabalho.IniciarAsync` (isolamento `ReadCommitted`),
    `RegistrarEventoProcessado.sql` no `BankDbContext` inscrito, duplicado → confirma e descarta como
    hoje; senão `ProcessarAsync` e `ConfirmarAsync`, nessa ordem e antes do ACK; `ConfirmarAsync` com
    duplicidade → `InvalidOperationException` com o nome da restrição; exceção no efeito → escopo
    descartado sem commit;
  - `TipoEvento` das métricas de consumo vem do manipulador;
  - no `StartAsync`, conferir que existe manipulador keyed para `Fila.NomeConsumidor`, senão
    `InvalidOperationException` (T005);
  - spans, `EventId` 5003 a 5007, mensagens e campos sem mudança.
- [X] T010 [US2] `msg/ConsumidorNotificacoesTransferencia.cs` e `msg/ConsumidorNotificacoesCobranca.cs`
  ficam como subclasses finas só com o `DescritorFila` da topologia (mesma categoria de logger e mesmo
  registro de serviço hospedado; research R4).
- [X] T011 [US2] `infra/DependencyInjection.cs`: registrar os dois manipuladores com
  `AddKeyedScoped<IManipuladorDeEventos, …>(NomesConsumidores.…)` onde hoje se registram os consumidores
  (sai daqui na T025).
- [X] T012 [P] [US2] Ajustar só o auxiliar `Ler` de `ut/Infrastructure/LeitorTransferenciaConcluidaTests.cs`
  e `ut/Infrastructure/LeitorCobrancaPagaTests.cs` para montar a entrada por `MensagemRabbitMq.De(corpo, propriedades)`;
  asserções (inclusive versão no cabeçalho) iguais.
- [X] T013 [US2] Verificar: build e suíte verdes, com os testes do Independent Test sem mudança de
  asserção, T004 e T005 verdes, e topologia igual à da T001.
- [X] T014 [US2] Commit `refactor(mensageria): entrada de eventos pelo manipulador e unidade de trabalho`.

**Checkpoint**: o consumo passa pela unidade compartilhada; o núcleo antigo ainda tem Notificações.

---

## Phase 4: User Story 1/3 (parte 1) - Notificações como módulo (Priority: P1) — etapa 2

**Goal**: domínio, aplicação, leitores, manipuladores e persistência no módulo, com
`NotificacoesDbContext` ainda em `public` (research R6 a R11). **Commit intermediário**: hosts e
testes ainda não compilam (religados na Phase 5).

- [X] T015 [US1] Criar `mnc/Bank.Modulos.Notificacoes.Contratos.csproj` no padrão do contrato de
  Cobranças (só `Bank.SharedKernel`, sem pacotes; MOD-04) e `mnc/ContratosNotificacoesAssemblyMarker.cs`
  (`public static class`, sem membros; research R7). Nenhum tipo de negócio (FR-010).
- [X] T016 [US1] Criar `mno/Bank.Modulos.Notificacoes.csproj` no padrão de `mco/Bank.Modulos.Cobrancas.csproj`
  (research R14):
  - referências: contrato de Notificações, contratos de Identidade, Transferências e Cobranças,
    `Bank.SharedKernel` e `Bank.SharedKernel.Infrastructure`; `FrameworkReference`
    `Microsoft.AspNetCore.App`; pacotes EF Core já usados pelos módulos; nenhum pacote novo;
  - `InternalsVisibleTo` para `Bank.UnitTests`, `Bank.IntegrationTests`, `Bank.ArchitectureTests` e
    `DynamicProxyGenAssembly2`.
- [X] T017 [US1] Incluir os dois projetos em `back/Bank.slnx` e os `COPY` dos `.csproj` em
  `back/Dockerfile`; referenciar o módulo em `api/Bank.Api.csproj`, `wrk/Bank.Worker.csproj` e nos três
  projetos de teste.
- [X] T018 [US1] Criar `mno/ModuloNotificacoes.cs` (única classe pública do módulo) com
  `AddModuloNotificacoes`, `AddModuloNotificacoesApi`, `AddModuloNotificacoesWorker` e
  `public const string NomeMedidor = "Bank.Notificacoes"`; sem `MapModuloNotificacoes` (FR-002).
- [X] T019 [US1] Acrescentar a linha de Notificações **depois da de Cobranças** em
  `api/Modulos/RegistroModulos.cs` (`AddModuloNotificacoes().AddModuloNotificacoesApi()`) e
  `wrk/Modulos/RegistroModulos.cs` (`AddModuloNotificacoes().AddModuloNotificacoesWorker()`) (research R10).
- [X] T020 [US1] `git mv` do domínio para `mno/Domain/`:
  `dom/Notificacoes/{NotificacaoAuditoria,NotificacaoAuditoriaId,TipoNotificacao,CanalNotificacao}.cs`.
  `Bank.Domain` fica só com `DomainAssemblyMarker` (não remover o projeto; FR-018).
- [X] T021 [US1] `git mv` da aplicação para `mno/Application/` (research R8):
  - `app/Notificacoes/{NotificarTransferenciaConcluida,NotificarCobrancaPaga,DestinatariosNotificacao}.cs`
    → `mno/Application/Notificacoes/`;
  - `app/Abstracoes/{INotificadorTransferencia,INotificadorCobranca,INotificacoesAuditoria}.cs`
    → `mno/Application/Abstracoes/` (`NotificacaoTransferencia` e `NotificacaoCobranca` vão junto);
  - `app/Observabilidade/MetricasNotificacoes.cs` → `mno/Application/Observabilidade/`, com medidor
    `ModuloNotificacoes.NomeMedidor`, instrumento `bank.notificacoes.enviadas`, mesma unidade, descrição
    e dimensão `papel`;
  - `DestinatariosNotificacao` continua usando `IConsultasIdentidade.ObterTitularesAsync`, com a mesma
    exceção para destinatário inexistente (FR-009).
- [X] T022 [US1] `git mv` da mensageria do contexto para `mno/Infrastructure/Mensageria/`:
  `msg/{LeitorTransferenciaConcluida,LeitorCobrancaPaga,ManipuladorDeEvento,ManipuladorTransferenciaConcluida,ManipuladorCobrancaPaga}.cs`
  (com `LeituraMensagem<T>`) e `msg/NomesConsumidores.cs`. A `TopologiaMensageria` do núcleo mantém os
  seus literais (comparados na T028).
- [X] T023 [US1] Persistência no módulo (research R9):
  - `git mv infra/Persistencia/Configuracoes/NotificacaoAuditoriaConfiguracao.cs mno/Infrastructure/Persistencia/Configuracoes/`
    sem mudar tabela `notificacoes_auditoria`, colunas, PK `pk_notificacoes_auditoria`, checks
    `ck_notificacoes_auditoria_tipo` (`comprovante_envio`, `aviso_credito`, `comprovante_cobranca`,
    `cobranca_paga`) e `ck_notificacoes_auditoria_canal` (`simulado`), índice único
    `ux_notificacoes_auditoria_evento_tipo` e índice `ix_notificacoes_auditoria_usuario_destino_id`;
    `tipo` e `canal` `varchar(30)`, `mensagem` `varchar(500)`;
  - `git mv infra/Persistencia/NotificacoesAuditoriaRepositorio.cs mno/Infrastructure/Persistencia/`,
    sobre o `NotificacoesDbContext`, ainda chamando `SaveChangesAsync` dentro da transação (R5);
  - criar `NotificacoesDbContext` (`NotificacoesAuditoria`, conversores de `NotificacaoAuditoriaId`,
    `EventoId` e `UsuarioId`; sem schema padrão ainda; histórico já como
    `notificacoes.__EFMigrationsHistory`);
  - criar `MigracoesNotificacoesNaInicializacao` (lê `Persistencia:AplicarMigracoesNaInicializacao`), no
    padrão de `MigracoesCobrancasNaInicializacao`.
- [X] T024 [US1] Preencher `mno/ModuloNotificacoes.cs` (research R10):
  - `AddModuloNotificacoes`: `AddBancoCompartilhado`, `AddContextoDeDados<NotificacoesDbContext>` e
    `INotificacoesAuditoria`;
  - `AddModuloNotificacoesApi`: só `MigracoesNotificacoesNaInicializacao`;
  - `AddModuloNotificacoesWorker`: `TimeProvider`, `MetricasNotificacoes`, os dois casos de uso,
    `DestinatariosNotificacao` e os manipuladores keyed `notificacoes-transferencias` e
    `notificacoes-cobrancas`.
- [X] T025 [US1] Núcleo antigo sem Notificações:
  - `infra/Persistencia/BankDbContext.cs`: sem o `DbSet`, a configuração e o conversor de
    `NotificacaoAuditoriaId`; sem o de `UsuarioId` se não sobrar uso (R9);
  - `infra/DependencyInjection.cs`: sem `INotificacoesAuditoria` e sem os manipuladores da T011
    (os dois consumidores ficam);
  - `app/DependencyInjection.cs`: sem `AddNotificacoes`;
  - `app/Bank.Application.csproj` e `infra/Bank.Infrastructure.csproj`: tirar as referências aos
    contratos de Transferências e Cobranças se não sobrar uso (R14).
- [X] T026 [US1] Migrations:
  - núcleo: `RemoverNotificacoesDoNucleo` (`BankDbContext`), **editada** para `Up` e `Down` vazios (sem
    `DropTable`; research R12);
  - módulo: `LinhaDeBase` (`NotificacoesDbContext`, em `mno/Infrastructure/Persistencia/Migrations/`) com
    `Up` e `Down` vazios, classe `internal`.
- [X] T027 [US1] Commit intermediário `refactor(notificacoes): Notificações como módulo` (o build dos
  hosts e testes volta na Phase 5; o projeto do módulo compila sozinho:
  `dotnet build back/src/Modulos/Notificacoes/Bank.Modulos.Notificacoes -warnaserror`).

---

## Phase 5: User Story 1/3 (parte 2) - Hosts, testes e fronteiras (Priority: P1) — etapa 3

**Goal**: os hosts só registram o módulo, os testes usam as referências novas e a verificação de
fronteira passa com a lista vazia.

**Independent Test**: suíte inteira verde (T036); `FronteirasTests` com `ExcecoesConhecidas` vazia.

### Testes novos (escrever antes)

- [ ] T028 [P] [US2] Criar `ut/Modulos/Notificacoes/ManipuladoresDeEventosTests.cs` (falha primeiro):
  cada nome de consumidor da `TopologiaMensageria` com consumidor tem um `IManipuladorDeEventos` keyed
  registrado por `AddModuloNotificacoesWorker`, e vice-versa; `TipoEvento` de cada um é
  `TransferenciaConcluidaV1.Tipo` / `CobrancaPagaV1.Tipo` (research R13).
- [ ] T029 [P] [US2] No mesmo arquivo, um caso por manipulador: leitura inválida vira
  `LeituraDeEvento.Invalida` com o mesmo motivo do leitor; leitura válida chama o notificador (dublê)
  com o conteúdo lido.

### Implementação

- [ ] T030 [US1] Hosts:
  - `wrk/Program.cs`: sem `AddNotificacoes`;
  - `wrk/Observability/TelemetriaWorker.cs`: `MeterNotificacoes = ModuloNotificacoes.NomeMedidor`
    (mesmo valor).
- [ ] T031 [P] [US1] Testes de unidade com `git mv` e só referências:
  `ut/Domain/NotificacaoAuditoriaTests.cs` → `ut/Domain/Notificacoes/`;
  `ut/Application/{NotificarTransferenciaConcluidaTests,NotificarCobrancaPagaTests}.cs` →
  `ut/Application/Notificacoes/`; `ut/Infrastructure/{LeitorTransferenciaConcluidaTests,LeitorCobrancaPagaTests}.cs`
  → `ut/Infrastructure/Notificacoes/`.
- [ ] T032 [P] [US1] Testes de integração com o contexto novo, só referências: `ConsumoIdempotenteTests`,
  `NotificacoesAuditoriaTests` (o dublê `NotificacoesAuditoriaQueFalham` passa a usar o
  `NotificacoesDbContext`), `NotificacoesCobrancaTests`, `NovaTentativaEDlqTests`,
  `EventoPendenteOutboxTests`, `PublicacaoOutboxTests` e `DadosSensiveisMensageriaTests`. Não mexer em
  `MigracaoIdentidadeTests` nem em `DadosBancariosMigracaoTests` (só cita o nome da migration
  `AdicionarNotificacoesAuditoria`) além de usings (research R13).
- [ ] T033 [US3] Arquitetura:
  - `arq/IdentificadoresTipadosTests.cs`: `"Notificacoes"` em `Contextos()` com o `NotificacoesDbContext`;
  - `arq/Modulos/CarregadorArquitetura.cs` com os dois assemblies novos;
  - `arq/Modulos/PontoDeRegistroTests.cs` (e demais testes de módulo) com `ModuloNotificacoes`;
  - remover regras que só existiam para dependências do núcleo antigo sobre Notificações, se houver
    (FR-011);
  - `arq/Modulos/ExcecoesConhecidas.cs` continua vazia.
- [ ] T034 [US3] Teste de fronteira negativo (US3, Independent Test), no padrão das specs 021 e 022:
  - em `exe/Violacoes/Iscas.cs`, uma isca `namespace Bank.Modulos.Notificacoes.Domain` com uma classe
    `NotificacaoAuditoria`;
  - em `exe/Violacoes/ForaDosModulos.cs`, um tipo fora dos módulos que referencia
    `Modulos.Notificacoes.Domain.NotificacaoAuditoria`;
  - conferir que a regra de `FronteirasTests` o acusa.
- [ ] T035 [US3] Fronteira por busca (quickstart, passo 2):
  - `git grep -n "Bank.Domain.Notificacoes\|Bank.Application.Notificacoes\|INotificador\|INotificacoesAuditoria\|MetricasNotificacoes" -- back/src/Bank.Domain back/src/Bank.Application back/src/Bank.Infrastructure back/src/Bank.Api back/src/Bank.Worker`
    vazio;
  - `git grep -n "Bank\.\(Domain\|Application\|Infrastructure\|Api\|Worker\)" -- back/src/Modulos/Notificacoes`
    vazio (FR-008);
  - `git diff main -- back/src/Modulos/Transferencias/Bank.Modulos.Transferencias.Contratos back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas.Contratos`
    vazio (FR-012);
  - `back/src/Bank.Domain` só com `DomainAssemblyMarker`.
- [ ] T036 [US1] Verificar: `dotnet build back/Bank.slnx -warnaserror` e suíte inteira verde (**primeiro
  ponto verde desde a T014**), com o Independent Test da US2 sem mudança de asserção e métricas e logs
  iguais à T001. Commit `refactor(notificacoes): hosts e testes pelo módulo Notificações`.

**Checkpoint**: Notificações extraído; consumo igual; fronteira com zero exceções.

---

## Phase 6: User Story 4 - Dados no schema `notificacoes` (Priority: P2) — etapa 4

**Goal**: a tabela no schema `notificacoes`, com histórico próprio e nenhuma FK entre schemas
(research R12, R13).

**Independent Test**: `MigracaoNotificacoesTests` verde em banco vazio e populado; os sete
`has-pending-model-changes` sem mudança.

### Testes da US4 (escrever antes)

- [ ] T037 [US4] Criar `it/MigracaoNotificacoesTests.cs` (falha primeiro), no padrão de
  `it/MigracaoCobrancasTests.cs`:
  - migradores na ordem do research R10: primeiro o `BankDbContext` (até `RemoverNotificacoesDoNucleo`)
    e depois o `NotificacoesDbContext` (`LinhaDeBase`, `MoverParaSchemaNotificacoes`);
  - banco vazio: `notificacoes.notificacoes_auditoria` existe; nada dela em `public`;
  - banco populado na versão da `main` (anterior a `RemoverNotificacoesDoNucleo`, com as quatro
    notificações de uma transferência e de uma cobrança): linhas preservadas; PK, checks e índices
    presentes (`pk_notificacoes_auditoria`, `ux_notificacoes_auditoria_evento_tipo`,
    `ix_notificacoes_auditoria_usuario_destino_id`, `ck_notificacoes_auditoria_tipo`,
    `ck_notificacoes_auditoria_canal`);
  - nenhuma FK toca `notificacoes.*` (FR-015);
  - evento já processado antes da migração, reprocessado depois, não gera notificação nova (SC-006);
  - `notificacoes."__EFMigrationsHistory"` com `LinhaDeBase` e `MoverParaSchemaNotificacoes`;
  - `public` só com `outbox_eventos` e `eventos_processados` do núcleo (FR-017).

### Implementação da US4

- [ ] T038 [US4] `HasDefaultSchema("notificacoes")` e `Schema = "notificacoes"` no `NotificacoesDbContext`.
- [ ] T039 [US4] Gerar `MoverParaSchemaNotificacoes` (`NotificacoesDbContext`) e editar:
  `EnsureSchema("notificacoes")` e `RenameTable("notificacoes_auditoria", newSchema: "notificacoes")`
  (sem trigger, sem cópia; o EF gera `ALTER TABLE … SET SCHEMA`, como no data-model); `Down` com `RenameTable` de volta (`newSchema: "public"`) e `DropSchema` só
  se vazio; classe `internal`.
- [ ] T040 [P] [US4] SQL de preparação dos testes de integração (research R13): **hoje nenhum teste toca
  a tabela depois da migração completa**. O único SQL sobre ela é o de `MigracaoIdentidadeTests`, que
  roda antes e continua com `public.notificacoes_auditoria`, sem mudança; em
  `NotificacoesAuditoriaTests` o nome aparece só em comentário e na asserção do nome da restrição.
  Tarefa de verificação: `git grep -n "notificacoes_auditoria" -- back/tests` só pode listar esses dois
  arquivos e o `MigracaoNotificacoesTests` (T037); se aparecer outro SQL executado depois da migração,
  usar `notificacoes.notificacoes_auditoria`.
- [ ] T041 [US4] Verificar:
  - os sete `has-pending-model-changes` (quickstart, passo 3), build e suíte verdes;
  - `git grep -n "notificacoes_auditoria" -- back/src ':!back/src/Bank.Infrastructure/Persistencia/Migrations' ':!back/src/Modulos/Notificacoes'`
    vazio (FR-016);
  - `fe/e2e` sem SQL sobre `notificacoes_auditoria`.

  Commit `feat(notificacoes): dados no schema notificacoes`.

**Checkpoint**: nenhuma FK, join ou SQL de produção atravessa `notificacoes`.

---

## Phase 7: Polish & Cross-Cutting Concerns — etapa 5

- [ ] T042 [P] `docs/desenvolvimento.md`, seção de módulos: Notificações, o contrato vazio, a entrada
  de eventos (`IManipuladorDeEventos` keyed pelo nome do consumidor, transação pela unidade
  compartilhada), o schema `notificacoes` e o núcleo antigo restante (cadastro de usuário, outbox,
  eventos processados e mensageria técnica; `Bank.Domain` vazio, para a #67).
- [ ] T043 Worker (quickstart, passo 5): consumidores, filas, filas de espera e DLQs iguais à `main`;
  transferência e cobrança paga com duas notificações cada e o mesmo texto; logs 5100 e 5110 com os
  mesmos campos; `bank.notificacoes.enviadas` por `papel`; mensagem com `type` errado vai para a DLQ
  sem nova tentativa, com o mesmo motivo.
- [ ] T044 Banco populado (quickstart, passo 4): Compose da `main` com as quatro notificações; subir a
  branch sobre o mesmo volume e conferir schema, total de linhas, índices, ausência de FK e o reenvio de
  um evento já processado sem notificação nova.
- [ ] T045 Testes e2e (quickstart, passo 6): `npx playwright test` verde sem mudança.
- [ ] T046 Fechamento:
  - comentar na #67 o que foi migrado (schema `notificacoes`, tabela movida, `LinhaDeBase`, histórico
    próprio, o que sobrou no `BankDbContext`: outbox e eventos processados, e que `Bank.Domain` ficou
    vazio, para ser removido na #67) (FR-018, SC-007);
  - marcar na #61 os checkboxes efetivamente concluídos;
  - pôr `**Status**: Implemented` em `spec.md`;
  - commit `docs(notificacoes): guia de desenvolvimento e fechamento da spec 023`.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependências.
- **Foundational (Phase 2)**: depende da T001.
- **US2 (Phase 3)**: depende da Phase 2 (`IManipuladorDeEventos`).
- **US1/US3 (Phase 4) → US1/US3 (Phase 5)**: um único bloco de compilação, em sequência. A T036 é o
  primeiro ponto verde desde a T014.
- **US4 (Phase 6)**: depende da T036.
- **Polish (Phase 7)**: depende de todas.

### User Story Dependencies

- **US2** é a primeira: é a única mudança de mecanismo, provada com o código de Notificações no lugar.
- **US1 e US3** andam juntas na extração (mesmos commits); US3 fecha a verificação depois que o código
  está no módulo.
- **US4** só depois da extração (o `BankDbContext` já não pode mapear a tabela).

### Within Each User Story

- Testes novos antes da implementação: T003 antes da T002; T004 e T005 antes das T006 a T010;
  T028 e T029 antes da T030; T037 antes das T038 e T039.
- Domínio → aplicação → mensageria → persistência → registro.
- Migrations geradas só depois da mudança de modelo correspondente (T026 depois das T023 e T025; T039
  depois da T038).

### Parallel Opportunities

- T004 e T005.
- T012 com T009 e T010, depois da T007.
- T028/T029, T031 e T032.
- T040 com T039.
- T042 com T043.

## Parallel Example: User Story 2 (testes)

```text
T004 MensagemRabbitMqTests em ut/Infrastructure/
T005 ConsumidorSemManipuladorTests em ut/Infrastructure/
```

## Parallel Example: User Story 1 (testes)

```text
T031 Testes de unidade movidos para ut/*/Notificacoes/
T032 Testes de integração com NotificacoesDbContext
T028 ManipuladoresDeEventosTests
```

## Implementation Strategy

### MVP First

O menor incremento que cumpre o objetivo da issue é **Phases 1 a 5** (até a T036): consumo pelo
manipulador e pela unidade compartilhada, Notificações extraído e fronteira com zero exceções. A
Phase 3 já é entregável sozinha (verde, sem mudança de fronteira).

### Incremental Delivery

1. Setup, fundação e US2: commit verde (entrada de eventos).
2. US1/US3: commit intermediário; Phase 5: commit verde.
3. US4: schema `notificacoes`, verde.
4. Polish: Worker, banco populado, e2e, #67 e #61.

## Notes

- Commits em Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- O PR só é aberto quando pedido, com `--assignee @me`.
- Os checkboxes da #61 só são marcados quando o item está efetivamente feito.
- Nenhuma asserção de comportamento muda (FR-019).
- Fora de escopo: qualquer funcionalidade da #71 (FR-020) e a remoção de `Bank.Domain` (#67).
